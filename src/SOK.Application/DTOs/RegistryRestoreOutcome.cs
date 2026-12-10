namespace SOK.Application.DTOs;

/// <summary>
/// Resultado de importar los archivos <c>.reg</c> de un manifiesto de
/// respaldo de registro, incluyendo la limpieza de valores y claves creados
/// despues del respaldo.
/// </summary>
public sealed record RegistryRestoreOutcome(
    int RestoredCount,
    int SkippedCount,
    IReadOnlyList<string> Failures,
    int PrunedValues = 0,
    int DeletedKeys = 0,
    IReadOnlyList<string>? Warnings = null);
