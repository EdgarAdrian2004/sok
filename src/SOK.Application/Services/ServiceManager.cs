using System.Globalization;
using System.Text.Json;
using SOK.Application.Abstractions;
using SOK.Application.Common;
using SOK.Application.DTOs;
using SOK.Domain.Abstractions;
using SOK.Domain.Entities;
using SOK.Domain.Enums;

namespace SOK.Application.Services;

/// <summary>
/// Orquesta el módulo de gestión de servicios: consulta el estado del SCM,
/// crea un respaldo antes de cada cambio y registra el resultado en la
/// bitácora. La regla de oro de SOK se aplica en todas las escrituras.
/// </summary>
public sealed class ServiceManager : IServiceManager
{
    private static readonly JsonSerializerOptions ServiceJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IServiceControlService _serviceControl;
    private readonly IServicesBackupService _backupService;
    private readonly IBackupRepository _backupRepository;
    private readonly ILogService _logService;
    private readonly IAppPathProvider _pathProvider;

    public ServiceManager(
        IServiceControlService serviceControl,
        IServicesBackupService backupService,
        IBackupRepository backupRepository,
        ILogService logService,
        IAppPathProvider pathProvider)
    {
        _serviceControl = serviceControl ?? throw new ArgumentNullException(nameof(serviceControl));
        _backupService = backupService ?? throw new ArgumentNullException(nameof(backupService));
        _backupRepository = backupRepository ?? throw new ArgumentNullException(nameof(backupRepository));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _pathProvider = pathProvider ?? throw new ArgumentNullException(nameof(pathProvider));
    }

    public async Task<IReadOnlyList<ServiceEntry>> GetCatalogAsync(CancellationToken cancellationToken = default)
    {
        var definitions = ServiceCatalog.CreateDefinitions();
        var snapshots = await _serviceControl
            .GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        var byName = snapshots
            .GroupBy(snapshot => snapshot.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var definition in definitions)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (byName.TryGetValue(definition.Id, out var snapshot))
            {
                definition.Exists = true;
                definition.StartMode = snapshot.StartMode;
                definition.State = snapshot.State;
            }
            else
            {
                definition.Exists = false;
                definition.StartMode = ServiceStartMode.Desconocido;
                definition.State = ServiceState.Desconocido;
            }
        }

        return definitions;
    }

    public async Task<ServiceOperationResult> SetDisabledAsync(
        string serviceName,
        bool disabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        var entry = ServiceCatalog.CreateDefinitions()
            .FirstOrDefault(definition => string.Equals(definition.Id, serviceName, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"No existe el servicio '{serviceName}' en el catálogo.", nameof(serviceName));

        var snapshot = await _serviceControl
            .GetAsync(entry.Id, cancellationToken)
            .ConfigureAwait(false);

        if (snapshot is null)
        {
            return ServiceOperationResult.Completed(
                0,
                1,
                null,
                new[] { $"{entry.DisplayName}: el servicio no existe en este equipo." },
                $"«{entry.DisplayName}» no está instalado en este equipo.");
        }

        entry.Exists = true;
        entry.StartMode = snapshot.StartMode;
        entry.State = snapshot.State;

        var desired = disabled ? ServiceStatus.Deshabilitado : ServiceStatus.Habilitado;
        if (entry.Status == desired)
        {
            return ServiceOperationResult.NoChange(
                disabled
                    ? $"«{entry.DisplayName}» ya estaba deshabilitado."
                    : $"«{entry.DisplayName}» ya estaba habilitado.");
        }

        var backup = await CreateBackupAsync(
            new[] { entry.Id },
            $"Servicios: {entry.DisplayName}",
            cancellationToken).ConfigureAwait(false);

        var targetMode = disabled ? ServiceStartMode.Deshabilitado : entry.DefaultStartMode;
        var modeSource = "catálogo";

        if (!disabled)
        {
            var prior = await ResolvePriorModesAsync(
                new[] { entry.Id },
                cancellationToken).ConfigureAwait(false);

            if (prior.TryGetValue(entry.Id, out var previous))
            {
                targetMode = previous.Mode;
                modeSource = previous.Source;
            }
        }

        try
        {
            var stopped = true;
            if (disabled)
            {
                stopped = await _serviceControl
                    .TryStopAsync(entry.Id, cancellationToken)
                    .ConfigureAwait(false);

                await _serviceControl
                    .SetStartModeAsync(entry.Id, ServiceStartMode.Deshabilitado, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                await _serviceControl
                    .SetStartModeAsync(entry.Id, targetMode, cancellationToken)
                    .ConfigureAwait(false);
            }

            var after = await _serviceControl
                .GetAsync(entry.Id, cancellationToken)
                .ConfigureAwait(false);

            var applied = after is not null && after.StartMode == targetMode;

            var action = disabled ? "Deshabilitar servicio" : "Habilitar servicio";
            var detail = applied
                ? BuildDetail(entry, after!, stopped)
                : $"Estado resultante: {after?.StartMode.ToString() ?? "desconocido"}.";

            if (applied && !disabled)
            {
                detail += $" Tipo de inicio recuperado del {modeSource}.";
            }

            await _logService.LogAsync(
                LogModule.Servicios,
                action,
                entry.Id,
                applied ? ActionResult.Exitoso : ActionResult.Fallido,
                detail,
                backup.Id,
                cancellationToken).ConfigureAwait(false);

            if (!applied)
            {
                return ServiceOperationResult.Completed(
                    0,
                    1,
                    backup.FilePath,
                    new[] { $"{entry.DisplayName}: el tipo de inicio no se aplicó." },
                    $"No se pudo verificar el cambio en «{entry.DisplayName}».",
                    backup.Id);
            }

            var message = disabled
                ? $"«{entry.DisplayName}» se deshabilitó correctamente."
                : $"«{entry.DisplayName}» se habilitó correctamente.";

            if (!stopped)
            {
                message += " El servicio seguía en ejecución; se detendrá al reiniciar Windows.";
            }

            return ServiceOperationResult.Completed(
                1,
                0,
                backup.FilePath,
                Array.Empty<string>(),
                message,
                backup.Id);
        }
        catch (Exception ex)
        {
            await _logService.LogAsync(
                LogModule.Servicios,
                disabled ? "Deshabilitar servicio" : "Habilitar servicio",
                entry.Id,
                ActionResult.Fallido,
                ex.Message,
                backup.Id,
                CancellationToken.None).ConfigureAwait(false);

            return ServiceOperationResult.Completed(
                0,
                1,
                backup.FilePath,
                new[] { $"{entry.DisplayName}: {ex.Message}" },
                $"No se pudo cambiar «{entry.DisplayName}»: {ex.Message}",
                backup.Id);
        }
    }

    public async Task<ServiceOperationResult> ApplyProfileAsync(
        ServiceProfile profile,
        CancellationToken cancellationToken = default)
    {
        var catalog = await GetCatalogAsync(cancellationToken).ConfigureAwait(false);

        var pending = catalog
            .Where(entry => entry.Exists &&
                            entry.IsDisabledByProfile(profile) &&
                            entry.Status != ServiceStatus.Deshabilitado)
            .ToList();

        if (pending.Count == 0)
        {
            return ServiceOperationResult.NoChange(
                $"El perfil {ProfileName(profile)} ya está aplicado en este equipo.");
        }

        var backup = await CreateBackupAsync(
            pending.Select(entry => entry.Id).ToList(),
            $"Perfil de servicios: {ProfileName(profile)}",
            cancellationToken).ConfigureAwait(false);

        var applied = 0;
        var failures = new List<string>();

        foreach (var entry in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await _serviceControl
                    .TryStopAsync(entry.Id, cancellationToken)
                    .ConfigureAwait(false);

                await _serviceControl
                    .SetStartModeAsync(entry.Id, ServiceStartMode.Deshabilitado, cancellationToken)
                    .ConfigureAwait(false);

                var after = await _serviceControl
                    .GetAsync(entry.Id, cancellationToken)
                    .ConfigureAwait(false);

                if (after?.StartMode == ServiceStartMode.Deshabilitado)
                {
                    applied++;
                }
                else
                {
                    failures.Add($"{entry.DisplayName}: tipo de inicio {after?.StartMode.ToString() ?? "desconocido"}.");
                }
            }
            catch (Exception ex)
            {
                failures.Add($"{entry.DisplayName}: {ex.Message}");
            }
        }

        var success = failures.Count == 0;
        var detail = $"{applied} de {pending.Count} servicios deshabilitados.";
        if (!success)
        {
            detail += " Fallos: " + string.Join("; ", failures);
        }

        await _logService.LogAsync(
            LogModule.Servicios,
            $"Aplicar perfil {ProfileName(profile)}",
            null,
            success ? ActionResult.Exitoso : ActionResult.Fallido,
            detail,
            backup.Id,
            cancellationToken).ConfigureAwait(false);

        return ServiceOperationResult.Completed(
            applied,
            failures.Count,
            backup.FilePath,
            failures,
            success
                ? $"Perfil {ProfileName(profile)} aplicado: {applied} servicios deshabilitados."
                : $"Perfil {ProfileName(profile)} aplicado parcialmente: {applied} correctos y {failures.Count} con error.",
            backup.Id);
    }

    private static string ProfileName(ServiceProfile profile) =>
        profile == ServiceProfile.Gamer ? "Gamer" : "Ofimático";

    public async Task<ServiceOperationResult> ApplyDisabledAsync(
        IReadOnlyCollection<string> serviceNames,
        bool disabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceNames);

        var definitions = ServiceCatalog.CreateDefinitions()
            .ToDictionary(entry => entry.Id, StringComparer.OrdinalIgnoreCase);

        var pending = new List<ServiceEntry>();
        var failures = new List<string>();

        foreach (var name in serviceNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!definitions.TryGetValue(name, out var entry))
            {
                failures.Add($"Servicio desconocido: «{name}».");
                continue;
            }

            var snapshot = await _serviceControl
                .GetAsync(entry.Id, cancellationToken)
                .ConfigureAwait(false);

            if (snapshot is null)
            {
                failures.Add($"{entry.DisplayName}: no existe en este equipo.");
                continue;
            }

            entry.Exists = true;
            entry.StartMode = snapshot.StartMode;
            entry.State = snapshot.State;

            var desired = disabled ? ServiceStatus.Deshabilitado : ServiceStatus.Habilitado;
            if (entry.Status != desired)
            {
                pending.Add(entry);
            }
        }

        if (pending.Count == 0)
        {
            var message = failures.Count == 0
                ? disabled
                    ? "Los servicios del perfil ya estaban deshabilitados."
                    : "Los servicios del perfil ya estaban habilitados."
                : string.Join(" ", failures);

            return failures.Count == 0
                ? ServiceOperationResult.NoChange(message)
                : ServiceOperationResult.Completed(0, failures.Count, null, failures, message);
        }

        var backup = await CreateBackupAsync(
            pending.Select(entry => entry.Id).ToList(),
            disabled ? "Ajustes de servicios del perfil" : "Habilitación de servicios del perfil",
            cancellationToken).ConfigureAwait(false);

        var priorModes = await ResolvePriorModesAsync(
            pending.Select(entry => entry.Id).ToList(),
            cancellationToken).ConfigureAwait(false);

        var applied = 0;

        foreach (var entry in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var expected = disabled ? ServiceStartMode.Deshabilitado : entry.DefaultStartMode;

                if (disabled)
                {
                    await _serviceControl
                        .TryStopAsync(entry.Id, cancellationToken)
                        .ConfigureAwait(false);

                    await _serviceControl
                        .SetStartModeAsync(entry.Id, ServiceStartMode.Deshabilitado, cancellationToken)
                        .ConfigureAwait(false);
                }
                else
                {
                    if (priorModes.TryGetValue(entry.Id, out var previous))
                    {
                        expected = previous.Mode;
                    }

                    await _serviceControl
                        .SetStartModeAsync(entry.Id, expected, cancellationToken)
                        .ConfigureAwait(false);
                }

                var after = await _serviceControl
                    .GetAsync(entry.Id, cancellationToken)
                    .ConfigureAwait(false);

                if (after?.StartMode == expected)
                {
                    applied++;
                }
                else
                {
                    failures.Add($"{entry.DisplayName}: tipo de inicio {after?.StartMode.ToString() ?? "desconocido"}.");
                }
            }
            catch (Exception ex)
            {
                failures.Add($"{entry.DisplayName}: {ex.Message}");
            }
        }

        var success = failures.Count == 0;
        var action = disabled
            ? "Deshabilitar servicios del perfil"
            : "Habilitar servicios del perfil";
        var detail = $"{applied} de {pending.Count} servicios actualizados.";
        if (!success)
        {
            detail += " Fallos: " + string.Join("; ", failures);
        }

        await _logService.LogAsync(
            LogModule.Servicios,
            action,
            null,
            success ? ActionResult.Exitoso : ActionResult.Fallido,
            detail,
            backup.Id,
            cancellationToken).ConfigureAwait(false);

        return ServiceOperationResult.Completed(
            applied,
            failures.Count,
            backup.FilePath,
            failures,
            success
                ? $"{action}: {applied} servicios actualizados."
                : $"{action}: {applied} correctos y {failures.Count} con error.",
            backup.Id);
    }

    private static string BuildDetail(ServiceEntry entry, ServiceSnapshot after, bool stopped)
    {
        var state = after.State == ServiceState.EnEjecucion ? "en ejecución" : "detenido";
        var stopNote = stopped ? string.Empty : " (no se pudo detener)";
        return $"{entry.DisplayName}: tipo de inicio {after.StartMode}; estado {state}{stopNote}.";
    }

    /// <summary>
    /// Recupera el tipo de inicio previo de los servicios indicados a partir
    /// del respaldo de servicios mas reciente. Si no hay un respaldo legible,
    /// el diccionario queda vacio y se usan los valores del catalogo.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, PriorMode>> ResolvePriorModesAsync(
        IReadOnlyCollection<string> serviceNames,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, PriorMode>(StringComparer.OrdinalIgnoreCase);

        if (serviceNames.Count == 0)
        {
            return result;
        }

        var wanted = new HashSet<string>(serviceNames, StringComparer.OrdinalIgnoreCase);

        try
        {
            var backups = await _backupRepository
                .GetAllAsync(cancellationToken)
                .ConfigureAwait(false);

            var latest = backups?
                .Where(backup => backup.BackupType == BackupType.Servicios
                                 && !string.IsNullOrWhiteSpace(backup.FilePath)
                                 && File.Exists(backup.FilePath))
                .OrderByDescending(backup => backup.CreatedAt)
                .FirstOrDefault();

            if (latest is null)
            {
                return result;
            }

            var json = await File
                .ReadAllTextAsync(latest.FilePath, cancellationToken)
                .ConfigureAwait(false);

            var entries = JsonSerializer.Deserialize<List<ServiceBackupEntryDto>>(json, ServiceJsonOptions);

            if (entries is null)
            {
                return result;
            }

            foreach (var entry in entries)
            {
                if (string.IsNullOrWhiteSpace(entry.Name) || !wanted.Contains(entry.Name))
                {
                    continue;
                }

                var mode = ServiceStartModeParser.Parse(entry.StartMode);
                if (mode == ServiceStartMode.Desconocido)
                {
                    continue;
                }

                result[entry.Name] = new PriorMode(mode, $"respaldo #{latest.Id}");
            }
        }
        catch
        {
            // Sin un respaldo legible, se usan los valores del catalogo.
        }

        return result;
    }

    private readonly record struct PriorMode(ServiceStartMode Mode, string Source);

    private async Task<Backup> CreateBackupAsync(
        IReadOnlyCollection<string> serviceNames,
        string description,
        CancellationToken cancellationToken)
    {
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
        var backupDirectory = Path.Combine(_pathProvider.BackupDirectory, "servicios_" + timestamp);
        Directory.CreateDirectory(backupDirectory);

        var filePath = await _backupService
            .CreateBackupForServicesAsync(serviceNames, backupDirectory, cancellationToken)
            .ConfigureAwait(false);

        var hash = await Sha256Helper
            .ComputeFileHashAsync(filePath, cancellationToken)
            .ConfigureAwait(false);

        var backup = new Backup
        {
            Name = $"Respaldo de servicios {timestamp}",
            BackupType = BackupType.Servicios,
            FilePath = filePath,
            HashSha256 = hash,
            Description = description,
            CreatedAt = DateTime.Now
        };

        backup.Id = await _backupRepository
            .AddAsync(backup, cancellationToken)
            .ConfigureAwait(false);

        return backup;
    }
}
