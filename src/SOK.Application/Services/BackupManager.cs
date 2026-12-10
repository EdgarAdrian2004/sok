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

    public BackupManager(
        IRegistryBackupService registryBackupService,
        IServicesBackupService servicesBackupService,
        IBackupRepository backupRepository,
        ILogService logService,
        IAppPathProvider pathProvider)
    {
        _registryBackupService = registryBackupService ?? throw new ArgumentNullException(nameof(registryBackupService));
        _servicesBackupService = servicesBackupService ?? throw new ArgumentNullException(nameof(servicesBackupService));
        _backupRepository = backupRepository ?? throw new ArgumentNullException(nameof(backupRepository));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _pathProvider = pathProvider ?? throw new ArgumentNullException(nameof(pathProvider));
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
