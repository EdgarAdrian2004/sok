using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using SOK.Application.Abstractions;
using SOK.Application.DTOs;

namespace SOK.Infrastructure.Windows;

/// <summary>
/// Libera el working set de los procesos activos con <c>EnumProcesses</c>,
/// <c>OpenProcess</c> y <c>EmptyWorkingSet</c>. Excluye el proceso de SOK y
/// los procesos críticos del sistema. Los procesos protegidos o sin permisos
/// suficientes se contabilizan como fallidos y no interrumpen la operación.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MemoryReleaseService : IMemoryReleaseService
{
    private static readonly HashSet<string> CriticalProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "System",
        "Idle",
        "csrss",
        "wininit",
        "services",
        "lsass",
        "smss",
        "winlogon"
    };

    public Task<MemoryReleaseResult> ReleaseAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => ReleaseCore(cancellationToken), cancellationToken);

    private static MemoryReleaseResult ReleaseCore(CancellationToken cancellationToken)
    {
        var availableBefore = ReadAvailableBytes();
        var processIds = NativeMemoryMethods.EnumProcessIds();
        var selfProcessId = (uint)Environment.ProcessId;

        var succeeded = 0;
        var failed = 0;
        var skipped = 0;

        foreach (var processId in processIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (processId == selfProcessId || IsCriticalProcess(processId))
            {
                skipped++;
                continue;
            }

            var handle = NativeMemoryMethods.OpenProcess(processId);
            if (handle == IntPtr.Zero)
            {
                failed++;
                continue;
            }

            try
            {
                if (NativeMemoryMethods.EmptyWorkingSet(handle))
                {
                    succeeded++;
                }
                else
                {
                    failed++;
                }
            }
            finally
            {
                NativeMemoryMethods.CloseHandle(handle);
            }
        }

        var attempted = succeeded + failed;
        var availableAfter = ReadAvailableBytes();
        var freedBytes = Math.Max(0, availableAfter - availableBefore);
        var success = succeeded > 0;

        var message = success
            ? $"Se liberó memoria de {succeeded} de {attempted} procesos; " +
              $"{failed} no permitieron acceso y {skipped} se omitieron por ser críticos."
            : $"No se pudo liberar memoria de ningún proceso " +
              $"({failed} intentos sin acceso; {skipped} omitidos por ser críticos).";

        return new MemoryReleaseResult(
            success,
            attempted,
            succeeded,
            failed,
            skipped,
            freedBytes,
            message);
    }

    /// <summary>
    /// Indica si el proceso debe omitirse: el propio SOK, los procesos con
    /// identificadores reservados o los nombres críticos del sistema.
    /// </summary>
    private static bool IsCriticalProcess(uint processId)
    {
        if (processId <= 4)
        {
            return true;
        }

        try
        {
            using var process = Process.GetProcessById((int)processId);
            return CriticalProcessNames.Contains(process.ProcessName);
        }
        catch (ArgumentException)
        {
            // El proceso terminó entre la enumeración y la consulta.
            return true;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
        catch (Win32Exception)
        {
            return true;
        }
    }

    private static long ReadAvailableBytes()
    {
        var status = NativeMemoryMethods.GetMemoryStatus();
        return status.AvailPhys > long.MaxValue
            ? long.MaxValue
            : (long)status.AvailPhys;
    }
}
