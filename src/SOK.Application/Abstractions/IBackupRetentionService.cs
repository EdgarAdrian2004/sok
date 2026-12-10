namespace SOK.Application.Abstractions;

/// <summary>
/// Aplica la política de retención de respaldos y de bitácora: conserva los
/// respaldos completos más recientes y purga las entradas antiguas.
/// </summary>
public interface IBackupRetentionService
{
    /// <summary>
    /// Elimina los respaldos excedentes y las entradas antiguas de la
    /// bitácora. Devuelve la cantidad de respaldos eliminados.
    /// </summary>
    Task<int> ApplyAsync(CancellationToken cancellationToken = default);
}
