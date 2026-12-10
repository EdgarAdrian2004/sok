using System.Runtime.Versioning;
using Microsoft.Win32;

namespace SOK.Infrastructure.Windows;

/// <summary>
/// Utilidades para interpretar y modificar rutas del registro de Windows con
/// el formato abreviado que usa SOK (<c>HKCU\...</c>, <c>HKLM\...</c>).
/// Todas las operaciones usan explicitamente la vista de 64 bits.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class RegistryPathHelper
{
    public static (RegistryHive Hive, string SubPath) Parse(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

        var separator = fullPath.IndexOf('\\');
        var hiveName = separator < 0 ? fullPath : fullPath[..separator];
        var subPath = separator < 0 ? string.Empty : fullPath[(separator + 1)..];

        var hive = hiveName.ToUpperInvariant() switch
        {
            "HKCU" or "HKEY_CURRENT_USER" => RegistryHive.CurrentUser,
            "HKLM" or "HKEY_LOCAL_MACHINE" => RegistryHive.LocalMachine,
            "HKCR" or "HKEY_CLASSES_ROOT" => RegistryHive.ClassesRoot,
            "HKU" or "HKEY_USERS" => RegistryHive.Users,
            "HKCC" or "HKEY_CURRENT_CONFIG" => RegistryHive.CurrentConfig,
            _ => throw new ArgumentException($"Hive de registro desconocido: '{hiveName}'.", nameof(fullPath))
        };

        return (hive, subPath);
    }

    public static bool KeyExists(string fullPath)
    {
        var (hive, subPath) = Parse(fullPath);

        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(subPath, writable: false);
        return key is not null;
    }

    /// <summary>
    /// Devuelve los nombres de los valores que contiene la clave. Si la clave
    /// no existe, devuelve una coleccion vacia.
    /// </summary>
    public static IReadOnlyList<string> GetValueNames(string fullPath)
    {
        var (hive, subPath) = Parse(fullPath);

        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(subPath, writable: false);
        return key?.GetValueNames() ?? Array.Empty<string>();
    }

    public static bool ValueExists(string fullPath, string valueName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valueName);

        var (hive, subPath) = Parse(fullPath);

        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(subPath, writable: false);
        return key is not null && key.GetValue(valueName, null) is not null;
    }

    /// <summary>
    /// Elimina un valor de la clave. Devuelve <c>false</c> si la clave o el
    /// valor no existen o si no se tienen permisos.
    /// </summary>
    public static bool DeleteValue(string fullPath, string valueName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valueName);

        var (hive, subPath) = Parse(fullPath);

        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(subPath, writable: true);
        if (key is null)
        {
            return false;
        }

        try
        {
            key.DeleteValue(valueName, throwOnMissingValue: false);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Elimina una clave del registro con todos sus subclaves. Devuelve
    /// <c>false</c> si la clave no existe o si no se tienen permisos.
    /// </summary>
    public static bool DeleteKey(string fullPath)
    {
        var (hive, subPath) = Parse(fullPath);
        if (string.IsNullOrWhiteSpace(subPath))
        {
            return false;
        }

        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);

        try
        {
            baseKey.DeleteSubKeyTree(subPath, throwOnMissingSubKey: false);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Indica si la ruta pertenece a la rama de servicios del sistema, que no
    /// debe eliminarse por completo durante una restauracion.
    /// </summary>
    public static bool IsServiceKey(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

        return fullPath.StartsWith(@"HKLM\SYSTEM\", StringComparison.OrdinalIgnoreCase)
               || fullPath.StartsWith(@"HKEY_LOCAL_MACHINE\SYSTEM\", StringComparison.OrdinalIgnoreCase);
    }
}
