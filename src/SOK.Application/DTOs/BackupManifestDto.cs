namespace SOK.Application.DTOs;

/// <summary>
/// Manifiesto de un respaldo completo de SOK. Ademas de las rutas de los
/// archivos generados, guarda el hash SHA-256 de cada componente para que la
/// restauracion pueda verificar la integridad total antes de modificar el
/// sistema.
/// </summary>
/// <remarks>
/// <see cref="SchemaVersion"/> 1 es el formato original (sin hashes de
/// componentes); la version 2 los incluye. Los respaldos de la version 1 se
/// siguen aceptando, pero la verificacion de componentes queda deshabilitada
/// y se registra una advertencia.
/// </remarks>
public sealed class BackupManifestDto
{
    public int SchemaVersion { get; init; } = 2;

    public DateTime CreatedAt { get; init; }

    public string? Description { get; init; }

    /// <summary>Ruta del manifiesto de registro (<c>registry-manifest.json</c>).</summary>
    public string? Registry { get; init; }

    /// <summary>Ruta del respaldo de servicios (<c>services-backup.json</c>).</summary>
    public string? Services { get; init; }

    /// <summary>Hash SHA-256 del manifiesto de registro, si se registro.</summary>
    public string? RegistryManifestSha256 { get; init; }

    /// <summary>Hash SHA-256 del respaldo de servicios, si se registro.</summary>
    public string? ServicesSha256 { get; init; }
}
