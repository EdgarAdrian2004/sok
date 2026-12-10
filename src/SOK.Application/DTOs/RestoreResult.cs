namespace SOK.Application.DTOs;

/// <summary>
/// Resultado de restaurar un respaldo: claves de registro y servicios
/// devueltos a su estado anterior, mas los fallos y advertencias parciales.
/// </summary>
public sealed record RestoreResult(
    bool Success,
    int RegistryKeysRestored,
    int ServicesRestored,
    IReadOnlyList<string> Failures,
    string Message,
    int PrunedValues = 0,
    int DeletedKeys = 0,
    int ServiceStatesRestored = 0,
    string? PreRestoreBackupPath = null)
{
    public static RestoreResult Failed(string message) =>
        new(false, 0, 0, Array.Empty<string>(), message);
}
