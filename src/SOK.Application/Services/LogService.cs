using SOK.Application.Abstractions;
using SOK.Application.Common;
using SOK.Domain.Abstractions;
using SOK.Domain.Entities;
using SOK.Domain.Enums;

namespace SOK.Application.Services;

/// <summary>
/// Implementación de la bitácora: construye la entrada, la persiste en SQLite
/// y deja una copia en el archivo diario. Si la base de datos falla, el
/// archivo conserva el rastro del error.
/// </summary>
public sealed class LogService : ILogService
{
    private readonly ILogRepository _repository;

    public LogService(ILogRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task LogAsync(
        LogModule module,
        string action,
        string? targetKey,
        ActionResult result,
        string? detail = null,
        int? backupId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);

        var entry = new LogEntry
        {
            Timestamp = DateTime.Now,
            Module = module,
            Action = action.Trim(),
            TargetKey = string.IsNullOrWhiteSpace(targetKey) ? null : targetKey.Trim(),
            Result = result,
            Detail = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim(),
            BackupId = backupId
        };

        var level = result switch
        {
            ActionResult.Fallido => "ERROR",
            ActionResult.Revertido => "INFO",
            _ => "INFO"
        };

        var summary = $"{module} | {entry.Action} | {entry.TargetKey ?? "-"} | {entry.Detail ?? "-"}";

        try
        {
            await _repository
                .AddAsync(entry, cancellationToken)
                .ConfigureAwait(false);

            SokFileLog.Write(level, summary);
        }
        catch (Exception ex)
        {
            SokFileLog.Write("ERROR", summary, ex);
            throw;
        }
    }
}
