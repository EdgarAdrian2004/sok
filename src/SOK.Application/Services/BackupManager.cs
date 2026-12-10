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
/// Crea un respaldo completo: exporta el registro, exporta los servicios,
/// genera un manifiesto con el hash SHA-256 de cada componente y registra los
/// metadatos. Si la operacion falla, la carpeta parcial se elimina para no
/// dejar respaldos huérfanos.
/// </summary>
public sealed class BackupManager : IBackupManager
{
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly IRegistryBackupService _registryBackupService;
    private readonly IServicesBackupService _servicesBackupService;
    private readonly IBackupRepository _backupRepository;
    private readonly ILogService _logService;
    private readonly IAppPathProvider _pathProvider;
    private readonly IBackupRetentionService? _retentionService;

    public BackupManager(
        IRegistryBackupService registryBackupService,
        IServicesBackupService servicesBackupService,
        IBackupRepository backupRepository,
        ILogService logService,
        IAppPathProvider pathProvider,
        IBackupRetentionService? retentionService = null)
    {
        _registryBackupService = registryBackupService ?? throw new ArgumentNullException(nameof(registryBackupService));
        _servicesBackupService = servicesBackupService ?? throw new ArgumentNullException(nameof(servicesBackupService));
        _backupRepository = backupRepository ?? throw new ArgumentNullException(nameof(backupRepository));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _pathProvider = pathProvider ?? throw new ArgumentNullException(nameof(pathProvider));
        _retentionService = retentionService;
    }

    public async Task<Backup> CreateFullBackupAsync(string? description = null, CancellationToken cancellationToken = default)
    {
        var backupDirectory = CreateUniqueBackupDirectory();

        try
        {
            Directory.CreateDirectory(backupDirectory);

            var registryManifestPath = await _registryBackupService
                .CreateBackupAsync(backupDirectory, cancellationToken)
                .ConfigureAwait(false);

            var servicesFilePath = await _servicesBackupService
                .CreateBackupAsync(backupDirectory, cancellationToken)
                .ConfigureAwait(false);

            var registryManifestHash = await Sha256Helper
                .ComputeFileHashAsync(registryManifestPath, cancellationToken)
                .ConfigureAwait(false);

            var servicesHash = await Sha256Helper
                .ComputeFileHashAsync(servicesFilePath, cancellationToken)
                .ConfigureAwait(false);

            var name = Path.GetFileName(backupDirectory);
            var manifestPath = Path.Combine(backupDirectory, "backup-manifest.json");
            var manifest = new BackupManifestDto
            {
                SchemaVersion = 2,
                CreatedAt = DateTime.Now,
                Description = description,
                Registry = registryManifestPath,
                Services = servicesFilePath,
                RegistryManifestSha256 = registryManifestHash,
                ServicesSha256 = servicesHash
            };

            var manifestJson = JsonSerializer.Serialize(manifest, ManifestJsonOptions);

            await File.WriteAllTextAsync(manifestPath, manifestJson, cancellationToken).ConfigureAwait(false);

            var hash = await Sha256Helper
                .ComputeFileHashAsync(manifestPath, cancellationToken)
                .ConfigureAwait(false);

            var backup = new Backup
            {
                Name = $"Respaldo completo {name}",
                BackupType = BackupType.Completo,
                FilePath = manifestPath,
                HashSha256 = hash,
                Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                CreatedAt = DateTime.Now
            };

            backup.Id = await _backupRepository
                .AddAsync(backup, cancellationToken)
                .ConfigureAwait(false);

            await _logService.LogAsync(
                LogModule.Respaldos,
                "Crear respaldo completo",
                manifestPath,
                ActionResult.Exitoso,
                backup.Description,
                backup.Id,
                cancellationToken).ConfigureAwait(false);

            if (_retentionService is not null)
            {
                try
                {
                    await _retentionService
                        .ApplyAsync(cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    // La retención es best-effort: no invalida el respaldo.
                    SokFileLog.Write(
                        "ERROR",
                        "No se pudo aplicar la retención después del respaldo.",
                        ex);
                }
            }

            return backup;
        }
        catch (Exception ex)
        {
            TryDeleteDirectory(backupDirectory);

            await _logService.LogAsync(
                LogModule.Respaldos,
                "Crear respaldo completo",
                backupDirectory,
                ActionResult.Fallido,
                ex.Message,
                null,
                CancellationToken.None).ConfigureAwait(false);

            throw;
        }
    }

    public async Task DeleteBackupAsync(int backupId, CancellationToken cancellationToken = default)
    {
        var backup = await _backupRepository
            .GetByIdAsync(backupId, cancellationToken)
            .ConfigureAwait(false);

        if (backup is null)
        {
            return;
        }

        await _backupRepository
            .DeleteAsync(backupId, cancellationToken)
            .ConfigureAwait(false);

        BackupStorage.TryDelete(backup.FilePath, _pathProvider.BackupDirectory);

        await _logService.LogAsync(
            LogModule.Respaldos,
            "Eliminar respaldo",
            backup.Name,
            ActionResult.Exitoso,
            "Respaldo eliminado por retención o solicitud del usuario.",
            backup.Id,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Genera una carpeta unica para el respaldo. Incluye milisegundos y, si
    /// aun existe, un sufijo numerico para evitar colisiones.
    /// </summary>
    private string CreateUniqueBackupDirectory()
    {
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
        var directory = Path.Combine(_pathProvider.BackupDirectory, timestamp);

        var suffix = 2;
        while (Directory.Exists(directory))
        {
            directory = Path.Combine(
                _pathProvider.BackupDirectory,
                $"{timestamp}_{suffix.ToString(CultureInfo.InvariantCulture)}");
            suffix++;
        }

        return directory;
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch
        {
            // Un fallo al limpiar no debe ocultar el error original.
        }
    }
}
