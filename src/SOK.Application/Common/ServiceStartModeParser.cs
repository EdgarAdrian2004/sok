using SOK.Domain.Enums;

namespace SOK.Application.Common;

/// <summary>
/// Convierte los valores de tipo de inicio que reporta WMI al enum de SOK.
/// Centraliza el mapeo para que el respaldo y la restauracion interpreten los
/// mismos nombres.
/// </summary>
internal static class ServiceStartModeParser
{
    public static ServiceStartMode Parse(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "auto" or "automatic" => ServiceStartMode.Automatico,
            "manual" => ServiceStartMode.Manual,
            "disabled" => ServiceStartMode.Deshabilitado,
            "boot" or "system" => ServiceStartMode.Automatico,
            _ => ServiceStartMode.Desconocido
        };
}
