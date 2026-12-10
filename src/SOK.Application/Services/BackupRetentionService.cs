using System.Globalization;
using SOK.Application.Abstractions;
using SOK.Application.Common;
using SOK.Domain.Abstractions;
using SOK.Domain.Entities;
using SOK.Domain.Enums;

namespace SOK.Application.Services;

/// <summary>
/// Retención automática: conserva los N respaldos completos más recientes,
/// mantiene los respaldos de servicios usados por la bitácora de los últimos
/// días y purga las entradas antiguas. Un fallo de borrado no interrumpe el
/// resto de la limpieza.
/// </summary>
public sealed class BackupRetentionService : IBackupRetentionService
{
    public const string BackupCountKey = "Retention.BackupCount";
    public const string LogDaysKey = "Retention.LogDays";

    private const int DefaultBackupCount = 10;
    private const int DefaultLogDays = 90;
    private const int RecentServiceDays = 7;

    private readonly IBackupRepository _backupRepository;
    private readonly ILogRepository _logRepository;
    private readonly ISettingsRepository _settingsRepository;
    private readonly IAppPathProvider _pathProvider;
    private readonly ILogService _logService;

    public BackupRetentionService(
        IBackupRepository backupRepository,
        ILogRepository logRepository,
        ISettingsRepository settingsRepository,
        IAppPathProvider pathProvider,
        ILogService logService)
    {
        _backupRepository = backupRepository ?? throw new ArgumentNullException(nameof(backupRepository));
        _logRepository = logRepository ?? throw new ArgumentNullException(nameof(logRepository));
        _settingsRepository = settingsRepository ?? throw new ArgumentNullException(nameof(settingsRepository));
        _pathProvider = pathProvider ?? throw new ArgumentNullException(nameof(pathProvider));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
    }

    public async Task<int> ApplyAsync(CancellationToken cancellationToken = default)
    {
        var backupCount = await ReadIntAsync(
            BackupCountKey,
            DefaultBackupCount,
            cancellationToken).ConfigureAwait(false);

        var logDays = await ReadIntAsync(
            LogDaysKey,
            DefaultLogDays,
            cancellationToken).ConfigureAwait(false);

        var backups = await _backupRepository
            .GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        var deletedBackups = 0;

        if (backups is { Count: > 0 })
        {
            var recentLogs = await _logRepository
                .GetSinceAsync(DateTime.Now.AddDays(-RecentServiceDays), cancellationToken)
                .ConfigureAwait(false);

            var referencedBackupIds = (recentLogs ?? Array.Empty<LogEntry>())
                .Where(entry => entry.BackupId.HasValue)
                .Select(entry => entry.BackupId!.Value)
                .ToHashSet();

            var fullBackups = backups
                .Where(backup => backup.BackupType == BackupType.Completo)
                .OrderByDescending(backup => backup.CreatedAt)
                .ThenByDescending(backup => backup.Id)
                .ToList();

            foreach (var backup in fullBackups.Skip(backupCount))
            {
                if (await DeleteBackupAsync(backup, cancellationToken).ConfigureAwait(false))
                {
                    deletedBackups++;
                }
            }

            var serviceCutoff = DateTime.Now.AddDays(-RecentServiceDays);

            foreach (var backup in backups.Where(backup => backup.BackupType == BackupType.Servicios))
            {
                if (backup.CreatedAt >= serviceCutoff || referencedBackupIds.Contains(backup.Id))
                {
                    continue;
                }

                if (await DeleteBackupAsync(backup, cancellationToken).ConfigureAwait(false))
                {
                    deletedBackups++;
                }
            }
        }

        await _logRepository
            .DeleteOlderThanAsync(DateTime.Now.AddDays(-logDays), cancellationToken)
            .ConfigureAwait(false);

        if (deletedBackups > 0)
        {
            await _logService.LogAsync(
                LogModule.Respaldos,
                "Retención de respaldos",
                null,
                ActionResult.Exitoso,
                $"{deletedBackups} respaldos eliminados; se conservan {backupCount} completos y {logDays} días de bitácora.",
                null,
                cancellationToken).ConfigureAwait(false);
        }

        return deletedBackups;
    }

    private async Task<bool> DeleteBackupAsync(Backup backup, CancellationToken cancellationToken)
    {
        try
        {
            await _backupRepository
                .DeleteAsync(backup.Id, cancellationToken)
                .ConfigureAwait(false);

            BackupStorage.TryDelete(backup.FilePath, _pathProvider.BackupDirectory);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            await _logService.LogAsync(
                LogModule.Respaldos,
                "Retención de respaldos",
                backup.Name,
                ActionResult.Fallido,
                ex.Message,
                backup.Id,
                CancellationToken.None).ConfigureAwait(false);

            return false;
        }
    }

    private async Task<int> ReadIntAsync(
        string key,
        int defaultValue,
        CancellationToken cancellationToken)
    {
        try
        {
            var setting = await _settingsRepository
                .GetAsync(key, cancellationToken)
                .ConfigureAwait(false);

            if (setting is not null &&
                int.TryParse(
                    setting.Value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var value) &&
                value > 0)
            {
                return value;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Una configuración ilegible usa el valor por defecto.
        }

        return defaultValue;
    }
}
