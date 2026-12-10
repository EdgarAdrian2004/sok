namespace SOK.Application.DTOs;

/// <summary>
/// Estado de un servicio de Windows en el momento del respaldo.
/// </summary>
public sealed class ServiceBackupEntryDto
{
    public string Name { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    /// <summary>Tipo de inicio observado (<c>Auto</c>, <c>Manual</c>, <c>Disabled</c>).</summary>
    public string StartMode { get; init; } = string.Empty;

    /// <summary>Estado observado (<c>Running</c>, <c>Stopped</c>, etc.).</summary>
    public string State { get; init; } = string.Empty;
}
