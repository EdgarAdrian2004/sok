using SOK.Domain.Entities;

namespace SOK.Application.Abstractions;

/// <summary>
/// Orquesta la creación de un respaldo completo (registro + servicios),
/// calcula su hash y guarda los metadatos en SQLite.
/// </summary>
public interface IBackupManager
{
    Task<Backup> CreateFullBackupAsync(string? description = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Elimina los metadatos y la carpeta del respaldo. Solo borra archivos
    /// que estén dentro del directorio de respaldos de SOK.
    /// </summary>
    Task DeleteBackupAsync(int backupId, CancellationToken cancellationToken = default);
}
