using System.Text.Json;
using SOK.Application.Abstractions;
using SOK.Application.Common;
using SOK.Application.DTOs;
using SOK.Domain.Abstractions;
using SOK.Domain.Entities;
using SOK.Domain.Enums;

namespace SOK.Application.Services;

/// <summary>
/// Orquesta la restauración de respaldos: verifica la integridad SHA-256
/// del manifiesto y de sus componentes, crea un respaldo previo (regla de
/// oro), importa las claves de registro y devuelve los servicios a su tipo
/// de inicio y estado anterior.
/// </summary>
public sealed class RestoreManager : IRestoreManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IBackupRepository _backupRepository;
    private readonly IRegistryRestoreService _registryRestoreService;
    private readonly IServiceControlService _serviceControl;
    private readonly ILogService _logService;
    private readonly IBackupManager _backupManager;

    public RestoreManager(
        IBackupRepository backupRepository,
        IRegistryRestoreService registryRestoreService,
        IServiceControlService serviceControl,
        ILogService logService,
        IBackupManager backupManager)
    {
        _backupRepository = backupRepository ?? throw new ArgumentNullException(nameof(backupRepository));
        _registryRestoreService = registryRestoreService ?? throw new ArgumentNullException(nameof(registryRestoreService));
        _serviceControl = serviceControl ?? throw new ArgumentNullException(nameof(serviceControl));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _backupManager = backupManager ?? throw new ArgumentNullException(nameof(backupManager));
    }

    public async Task<IReadOnlyList<BackupStatus>> GetBackupsAsync(
        CancellationToken cancellationToken = default)
    {
        var backups = await _backupRepository
            .GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        var statuses = new List<BackupStatus>();

        foreach (var backup in backups ?? Array.Empty<Backup>())
        {
            cancellationToken.ThrowIfCancellationRequested();

            var exists = File.Exists(backup.FilePath);
            var matches = false;

            if (exists)
            {
                try
                {
                    var hash = await Sha256Helper
                        .ComputeFileHashAsync(backup.FilePath, cancellationToken)
                        .ConfigureAwait(false);

                    matches = string.Equals(hash, backup.HashSha256, StringComparison.OrdinalIgnoreCase);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    matches = false;
                }
            }

            statuses.Add(new BackupStatus(
                backup.Id,
                backup.Name,
                backup.BackupType.ToString(),
                backup.FilePath,
                backup.Description ?? string.Empty,
                backup.CreatedAt,
                exists,
                matches));
        }

        return statuses;
    }

    public async Task<RestoreResult> RestoreAsync(
        int backupId,
        CancellationToken cancellationToken = default)
    {
        var backup = await _backupRepository
            .GetByIdAsync(backupId, cancellationToken)
            .ConfigureAwait(false);

        if (backup is null)
        {
            return await FailAsync(
                null,
                $"No existe el respaldo con identificador {backupId}.",
                cancellationToken).ConfigureAwait(false);
        }

        if (!File.Exists(backup.FilePath))
        {
            return await FailAsync(
                backup,
                $"No se encontró el archivo del respaldo: {backup.FilePath}",
                cancellationToken).ConfigureAwait(false);
        }

        var currentHash = await Sha256Helper
            .ComputeFileHashAsync(backup.FilePath, cancellationToken)
            .ConfigureAwait(false);

        if (!string.Equals(currentHash, backup.HashSha256, StringComparison.OrdinalIgnoreCase))
        {
            return await FailAsync(
                backup,
                "La verificación SHA-256 falló: el archivo del respaldo fue modificado.",
                cancellationToken).ConfigureAwait(false);
        }

        BackupManifestDto? manifest;
        try
        {
            var json = await File
                .ReadAllTextAsync(backup.FilePath, cancellationToken)
                .ConfigureAwait(false);

            manifest = JsonSerializer.Deserialize<BackupManifestDto>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            return await FailAsync(
                backup,
                $"No se pudo leer el manifiesto del respaldo: {ex.Message}",
                cancellationToken).ConfigureAwait(false);
        }

        if (manifest is null)
        {
            return await FailAsync(
                backup,
                "El manifiesto del respaldo está vacío.",
                cancellationToken).ConfigureAwait(false);
        }

        var warnings = new List<string>();

        var componentFailure = await VerifyComponentsAsync(backup, manifest, warnings, cancellationToken)
            .ConfigureAwait(false);

        if (componentFailure is not null)
        {
            return await FailAsync(backup, componentFailure, cancellationToken).ConfigureAwait(false);
        }

        // Regla de oro: restaurar tambien modifica el sistema, por lo que se
        // genera un respaldo del estado actual antes de aplicar el antiguo.
        Backup? preRestore;
        try
        {
            preRestore = await _backupManager
                .CreateFullBackupAsync($"Respaldo previo a restaurar «{backup.Name}»", cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return await FailAsync(
                backup,
                $"No se pudo crear el respaldo previo; la restauración se canceló: {ex.Message}",
                cancellationToken).ConfigureAwait(false);
        }

        var failures = new List<string>();
        var registryRestored = 0;
        var prunedValues = 0;
        var deletedKeys = 0;
        var servicesRestored = 0;
        var serviceStatesRestored = 0;

        if (!string.IsNullOrWhiteSpace(manifest.Registry))
        {
            try
            {
                var outcome = await _registryRestoreService
                    .RestoreFromManifestAsync(manifest.Registry, cancellationToken)
                    .ConfigureAwait(false);

                registryRestored = outcome.RestoredCount;
                prunedValues = outcome.PrunedValues;
                deletedKeys = outcome.DeletedKeys;
                failures.AddRange(outcome.Failures);

                if (outcome.Warnings is not null)
                {
                    warnings.AddRange(outcome.Warnings);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                failures.Add($"Registro: {ex.Message}");
            }
        }

        if (!string.IsNullOrWhiteSpace(manifest.Services))
        {
            var serviceOutcome = await RestoreServicesAsync(
                manifest.Services,
                cancellationToken).ConfigureAwait(false);

            servicesRestored = serviceOutcome.Restored;
            serviceStatesRestored = serviceOutcome.StatesRestored;
            failures.AddRange(serviceOutcome.Failures);
            warnings.AddRange(serviceOutcome.Warnings);
        }

        var success = failures.Count == 0;
        var detail = $"{registryRestored} claves de registro y {servicesRestored} servicios restaurados.";

        if (prunedValues > 0)
        {
            detail += $" {prunedValues} valores podados.";
        }

        if (deletedKeys > 0)
        {
            detail += $" {deletedKeys} claves eliminadas.";
        }

        if (serviceStatesRestored > 0)
        {
            detail += $" {serviceStatesRestored} estados de servicio restaurados.";
        }

        if (preRestore is not null)
        {
            detail += $" Respaldo previo #{preRestore.Id}.";
        }

        if (!success)
        {
            detail += " Fallos: " + string.Join("; ", failures);
        }

        foreach (var warning in warnings)
        {
            detail += " " + warning;
        }

        await _logService.LogAsync(
            LogModule.Respaldos,
            "Restaurar sistema",
            backup.Name,
            success ? ActionResult.Revertido : ActionResult.Fallido,
            detail,
            backup.Id,
            cancellationToken).ConfigureAwait(false);

        var message = success
            ? $"Respaldo «{backup.Name}» restaurado correctamente."
            : $"Restauración parcial de «{backup.Name}»: {failures.Count} con error.";

        if (warnings.Count > 0)
        {
            message += " Advertencias: " + string.Join(" ", warnings);
        }

        if (preRestore is not null)
        {
            message += $" Respaldo previo: {preRestore.FilePath}.";
        }

        return new RestoreResult(
            success,
            registryRestored,
            servicesRestored,
            failures,
            message,
            prunedValues,
            deletedKeys,
            serviceStatesRestored,
            preRestore?.FilePath);
    }

    /// <summary>
    /// Verifica el SHA-256 de los componentes del respaldo. Devuelve un mensaje
    /// de error si alguna verificacion falla, o <c>null</c> si todo es integro.
    /// Los respaldos de la version 1 no registran los hashes de componentes y
    /// se aceptan con una advertencia.
    /// </summary>
    private static async Task<string?> VerifyComponentsAsync(
        Backup backup,
        BackupManifestDto manifest,
        ICollection<string> warnings,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(manifest.Registry))
        {
            if (!string.IsNullOrWhiteSpace(manifest.RegistryManifestSha256))
            {
                if (!File.Exists(manifest.Registry))
                {
                    return "No se encontró el manifiesto de registro del respaldo.";
                }

                var hash = await Sha256Helper
                    .ComputeFileHashAsync(manifest.Registry, cancellationToken)
                    .ConfigureAwait(false);

                if (!string.Equals(hash, manifest.RegistryManifestSha256, StringComparison.OrdinalIgnoreCase))
                {
                    return "La verificación SHA-256 del manifiesto de registro falló: el respaldo fue modificado.";
                }
            }
            else
            {
                warnings.Add("Respaldo antiguo: no se verificó el hash del manifiesto de registro.");
            }
        }

        if (!string.IsNullOrWhiteSpace(manifest.Services))
        {
            if (!string.IsNullOrWhiteSpace(manifest.ServicesSha256))
            {
                if (!File.Exists(manifest.Services))
                {
                    return "No se encontró el respaldo de servicios.";
                }

                var hash = await Sha256Helper
                    .ComputeFileHashAsync(manifest.Services, cancellationToken)
                    .ConfigureAwait(false);

                if (!string.Equals(hash, manifest.ServicesSha256, StringComparison.OrdinalIgnoreCase))
                {
                    return "La verificación SHA-256 del respaldo de servicios falló: el respaldo fue modificado.";
                }
            }
            else
            {
                warnings.Add("Respaldo antiguo: no se verificó el hash del respaldo de servicios.");
            }
        }

        return null;
    }

    private async Task<ServiceRestoreOutcome> RestoreServicesAsync(
        string servicesFilePath,
        CancellationToken cancellationToken)
    {
        List<ServiceBackupEntryDto>? entries;

        try
        {
            var json = await File
                .ReadAllTextAsync(servicesFilePath, cancellationToken)
                .ConfigureAwait(false);

            entries = JsonSerializer.Deserialize<List<ServiceBackupEntryDto>>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            return new ServiceRestoreOutcome(
                0,
                0,
                new List<string> { $"Servicios: no se pudo leer el respaldo ({ex.Message})." },
                Array.Empty<string>());
        }

        if (entries is null)
        {
            return new ServiceRestoreOutcome(
                0,
                0,
                new List<string> { "Servicios: el respaldo está vacío." },
                Array.Empty<string>());
        }

        var restored = 0;
        var statesRestored = 0;
        var failures = new List<string>();
        var warnings = new List<string>();

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(entry.Name))
            {
                continue;
            }

            var mode = ServiceStartModeParser.Parse(entry.StartMode);
            if (mode == ServiceStartMode.Desconocido)
            {
                failures.Add($"{entry.Name}: tipo de inicio desconocido «{entry.StartMode}».");
                continue;
            }

            try
            {
                await _serviceControl
                    .SetStartModeAsync(entry.Name, mode, cancellationToken)
                    .ConfigureAwait(false);

                var after = await _serviceControl
                    .GetAsync(entry.Name, cancellationToken)
                    .ConfigureAwait(false);

                if (after?.StartMode != mode)
                {
                    failures.Add($"{entry.Name}: quedó en {after?.StartMode.ToString() ?? "desconocido"}.");
                    continue;
                }

                restored++;

                // Un servicio deshabilitado no puede quedar en ejecución; los
                // demas recuperan el estado que tenian al respaldar.
                if (mode != ServiceStartMode.Deshabilitado)
                {
                    var state = MapState(entry.State);
                    if (state.HasValue)
                    {
                        var changed = state == ServiceState.EnEjecucion
                            ? await _serviceControl.TryStartAsync(entry.Name, cancellationToken).ConfigureAwait(false)
                            : await _serviceControl.TryStopAsync(entry.Name, cancellationToken).ConfigureAwait(false);

                        if (changed)
                        {
                            statesRestored++;
                        }
                        else
                        {
                            warnings.Add($"{entry.Name}: no se pudo dejar en estado {state}.");
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                failures.Add($"{entry.Name}: {ex.Message}");
            }
        }

        return new ServiceRestoreOutcome(restored, statesRestored, failures, warnings);
    }

    private static ServiceState? MapState(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "running" => ServiceState.EnEjecucion,
            "stopped" => ServiceState.Detenido,
            _ => null
        };

    private async Task<RestoreResult> FailAsync(
        Backup? backup,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            await _logService.LogAsync(
                LogModule.Respaldos,
                "Restaurar sistema",
                backup?.Name,
                ActionResult.Fallido,
                message,
                backup?.Id,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Un fallo de la bitácora no debe ocultar el error de restauración.
        }

        return RestoreResult.Failed(message);
    }

    private sealed record ServiceRestoreOutcome(
        int Restored,
        int StatesRestored,
        IReadOnlyList<string> Failures,
        IReadOnlyList<string> Warnings);
}
