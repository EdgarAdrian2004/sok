using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using SOK.Application.Abstractions;
using SOK.Application.DTOs;

namespace SOK.Infrastructure.Windows;

/// <summary>
/// Obtiene el estado del equipo sin WMI en el camino caliente: los datos
/// estáticos se leen una vez del registro y del entorno, la CPU se calcula
/// con <c>GetSystemTimes</c>, la memoria con <c>GlobalMemoryStatusEx</c> y el
/// disco con <see cref="DriveInfo"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemInfoProvider : ISystemInfoProvider
{
    private const string WindowsVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    private const string ProcessorKey = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";
    private const string UnknownProcessor = "Procesador no disponible";

    private static readonly Lazy<StaticSystemInfo> StaticInfo =
        new(ReadStaticInfo, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly object _cpuSync = new();
    private ulong _lastIdle;
    private ulong _lastKernel;
    private ulong _lastUser;
    private bool _hasCpuSample;

    public Task<SystemSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run(ReadSnapshot, cancellationToken);
    }

    private SystemSnapshot ReadSnapshot()
    {
        var info = StaticInfo.Value;
        var (ramTotalBytes, ramUsedBytes) = ReadMemory();
        var (diskTotalBytes, diskFreeBytes) = ReadSystemDisk();

        // GetTickCount64 es aproximado: no descuenta el tiempo en suspensión.
        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);

        return new SystemSnapshot(
            info.OsName,
            info.ProcessorName,
            info.MachineName,
            ReadCpuUsage(),
            ramTotalBytes,
            ramUsedBytes,
            diskTotalBytes,
            diskFreeBytes,
            uptime);
    }

    /// <summary>
    /// Calcula el uso de CPU con la diferencia entre dos muestras de
    /// <c>GetSystemTimes</c>. La primera llamada solo guarda la línea base.
    /// </summary>
    private double ReadCpuUsage()
    {
        if (!NativeSystemMethods.TryGetSystemTimes(out var idle, out var kernel, out var user))
        {
            return 0;
        }

        lock (_cpuSync)
        {
            if (!_hasCpuSample)
            {
                _lastIdle = idle;
                _lastKernel = kernel;
                _lastUser = user;
                _hasCpuSample = true;
                return 0;
            }

            var idleDelta = idle - _lastIdle;
            var kernelDelta = kernel - _lastKernel;
            var userDelta = user - _lastUser;

            _lastIdle = idle;
            _lastKernel = kernel;
            _lastUser = user;

            // kernel incluye el tiempo inactivo: se descuenta para obtener
            // el tiempo realmente ocupado por el procesador.
            var total = kernelDelta + userDelta;
            if (total == 0)
            {
                return 0;
            }

            var busy = total > idleDelta ? total - idleDelta : 0;
            return Math.Clamp((double)busy / total * 100d, 0, 100);
        }
    }

    private static StaticSystemInfo ReadStaticInfo() =>
        new(ReadOsName(), ReadProcessorName(), Environment.MachineName);

    private static string ReadOsName()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(WindowsVersionKey, writable: false);

            if (key is not null)
            {
                var parts = new[]
                {
                    key.GetValue("ProductName") as string,
                    key.GetValue("DisplayVersion") as string,
                    key.GetValue("CurrentBuild") as string
                };

                var name = string.Join(
                    " ",
                    parts
                        .Where(part => !string.IsNullOrWhiteSpace(part))
                        .Select(part => part!.Trim()));

                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name;
                }
            }
        }
        catch
        {
            // Se usa la descripción del runtime como respaldo.
        }

        return RuntimeInformation.OSDescription;
    }

    private static string ReadProcessorName()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(ProcessorKey, writable: false);

            var name = (key?.GetValue("ProcessorNameString") as string)?.Trim();
            if (!string.IsNullOrWhiteSpace(name))
            {
                return name;
            }
        }
        catch
        {
            // Se usa el texto por defecto.
        }

        return UnknownProcessor;
    }

    private static (long TotalBytes, long UsedBytes) ReadMemory()
    {
        try
        {
            var status = NativeMemoryMethods.GetMemoryStatus();
            var total = ToInt64(status.TotalPhys);
            var available = ToInt64(status.AvailPhys);
            return (total, Math.Max(0, total - available));
        }
        catch
        {
            return (0, 0);
        }
    }

    private static (long TotalBytes, long FreeBytes) ReadSystemDisk()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory);
            if (!string.IsNullOrWhiteSpace(root))
            {
                var drive = new DriveInfo(root);
                if (drive.IsReady)
                {
                    return (drive.TotalSize, drive.AvailableFreeSpace);
                }
            }
        }
        catch
        {
            // Se conservan los valores por defecto.
        }

        return (0, 0);
    }

    private static long ToInt64(ulong value) =>
        value > long.MaxValue ? long.MaxValue : (long)value;

    private sealed record StaticSystemInfo(
        string OsName,
        string ProcessorName,
        string MachineName);
}
