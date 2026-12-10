using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SOK.Infrastructure.Windows;

/// <summary>
/// Llamadas nativas para leer los tiempos de CPU del sistema mediante
/// <c>GetSystemTimes</c> (kernel32).
/// </summary>
[SupportedOSPlatform("windows")]
internal static class NativeSystemMethods
{
    /// <summary>Estructura nativa <c>FILETIME</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileTime
    {
        public uint LowDateTime;
        public uint HighDateTime;

        /// <summary>Combina los dos contadores de 32 bits en un valor de 64 bits.</summary>
        public readonly ulong ToUInt64() =>
            ((ulong)HighDateTime << 32) | LowDateTime;
    }

    /// <summary>
    /// Devuelve el tiempo de CPU acumulado del sistema. El tiempo de
    /// <paramref name="kernel"/> incluye el tiempo <paramref name="idle"/>,
    /// tal como documenta Windows. Si la llamada falla, devuelve
    /// <c>false</c> y todos los contadores en cero.
    /// </summary>
    public static bool TryGetSystemTimes(out ulong idle, out ulong kernel, out ulong user)
    {
        if (!GetSystemTimes(out var idleTime, out var kernelTime, out var userTime))
        {
            idle = 0;
            kernel = 0;
            user = 0;
            return false;
        }

        idle = idleTime.ToUInt64();
        kernel = kernelTime.ToUInt64();
        user = userTime.ToUInt64();
        return true;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(
        out FileTime idleTime,
        out FileTime kernelTime,
        out FileTime userTime);
}
