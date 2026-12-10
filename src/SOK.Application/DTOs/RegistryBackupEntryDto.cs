namespace SOK.Application.DTOs;

/// <summary>
/// Entrada del manifiesto de respaldo de registro. Registra si la clave
/// existia en el equipo al momento del respaldo y que valores contenia, de
/// modo que la restauracion pueda devolver el estado anterior con fidelidad.
/// </summary>
public sealed class RegistryBackupEntryDto
{
    public string Key { get; init; } = string.Empty;

    /// <summary>Nombre del archivo <c>.reg</c> exportado, o <c>null</c> si no se respaldo.</summary>
    public string? FileName { get; init; }

    public string? HashSha256 { get; init; }

    public string? Error { get; init; }

    /// <summary>
    /// Indica si la clave existia al momento del respaldo. El valor por
    /// defecto es <c>true</c> para mantener compatibilidad con los manifiestos
    /// de la version 1, que no registraban este dato.
    /// </summary>
    public bool KeyExisted { get; init; } = true;

    /// <summary>
    /// Nombres de los valores que la clave contenia al momento del respaldo.
    /// Es <c>null</c> en los manifiestos de la version 1.
    /// </summary>
    public IReadOnlyList<string>? ValueNames { get; init; }
}
