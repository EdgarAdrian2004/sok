using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using SOK.Application.Abstractions;
using SOK.Application.Common;
using SOK.Application.DTOs;

namespace SOK.Infrastructure.Windows;

/// <summary>
/// Exporta claves del registro de Windows con reg.exe y genera un
/// manifiesto con el hash SHA-256 de cada archivo .reg. El respaldo completo
/// es estricto: si una clave existente no se puede exportar, se aborta la
/// operacion para no dejar el sistema sin un respaldo util.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class RegistryBackupService : IRegistryBackupService
{
    /// <summary>
    /// Claves del registro que conforman el respaldo completo. Se exponen como
    /// internas para que la restauracion pueda reconocerlas.
    /// </summary>
    internal static readonly string[] RegistryKeys =
    {
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection",
        @"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection",
        @"HKLM\SYSTEM\CurrentControlSet\Services\DiagTrack"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly TimeSpan ExportTimeout = TimeSpan.FromSeconds(30);

    public async Task<string> CreateBackupAsync(string destinationDirectory, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);

        var registryDirectory = Path.Combine(destinationDirectory, "registry");
        Directory.CreateDirectory(registryDirectory);

        var entries = new List<RegistryBackupEntryDto>();

        foreach (var key in RegistryKeys)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var keyExisted = RegistryPathHelper.KeyExists(key);
            var valueNames = keyExisted
                ? RegistryPathHelper.GetValueNames(key)
                : Array.Empty<string>();

            if (!keyExisted)
            {
                entries.Add(new RegistryBackupEntryDto
                {
                    Key = key,
                    FileName = null,
                    HashSha256 = null,
                    Error = null,
                    KeyExisted = false,
                    ValueNames = Array.Empty<string>()
                });
                continue;
            }

            var fileName = SanitizeFileName(key) + ".reg";
            var filePath = Path.Combine(registryDirectory, fileName);
            var (success, error) = await ExportKeyAsync(key, filePath, cancellationToken).ConfigureAwait(false);

            if (!success)
            {
                throw new InvalidOperationException(
                    $"No se pudo respaldar la clave '{key}': {error}");
            }

            var hash = await Sha256Helper
                .ComputeFileHashAsync(filePath, cancellationToken)
                .ConfigureAwait(false);

            entries.Add(new RegistryBackupEntryDto
            {
                Key = key,
                FileName = fileName,
                HashSha256 = hash,
                Error = null,
                KeyExisted = true,
                ValueNames = valueNames
            });
        }

        if (entries.All(entry => !entry.KeyExisted))
        {
            throw new InvalidOperationException(
                "Ninguna de las claves del registro existe en este equipo; no se genero el respaldo.");
        }

        var manifestPath = Path.Combine(registryDirectory, "registry-manifest.json");
        var manifestJson = JsonSerializer.Serialize(entries, JsonOptions);
        await File.WriteAllTextAsync(manifestPath, manifestJson, cancellationToken).ConfigureAwait(false);

        return manifestPath;
    }

    public async Task<string> CreateBackupForKeysAsync(
        IReadOnlyCollection<string> registryKeys,
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(registryKeys);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);

        var registryDirectory = Path.Combine(destinationDirectory, "registry");
        Directory.CreateDirectory(registryDirectory);

        var entries = new List<RegistryBackupEntryDto>();

        foreach (var key in registryKeys.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!RegistryPathHelper.KeyExists(key))
            {
                entries.Add(new RegistryBackupEntryDto
                {
                    Key = key,
                    FileName = null,
                    HashSha256 = null,
                    Error = "La clave no existe en este equipo; no requiere respaldo.",
                    KeyExisted = false,
                    ValueNames = Array.Empty<string>()
                });
                continue;
            }

            var valueNames = RegistryPathHelper.GetValueNames(key);
            var fileName = SanitizeFileName(key) + ".reg";
            var filePath = Path.Combine(registryDirectory, fileName);
            var (success, error) = await ExportKeyAsync(key, filePath, cancellationToken).ConfigureAwait(false);

            if (!success)
            {
                // La regla de oro exige respaldar antes de modificar: si una
                // clave existente no se puede exportar, se aborta la operación.
                throw new InvalidOperationException(
                    $"No se pudo respaldar la clave '{key}': {error}");
            }

            var hash = await Sha256Helper
                .ComputeFileHashAsync(filePath, cancellationToken)
                .ConfigureAwait(false);

            entries.Add(new RegistryBackupEntryDto
            {
                Key = key,
                FileName = fileName,
                HashSha256 = hash,
                Error = null,
                KeyExisted = true,
                ValueNames = valueNames
            });
        }

        var manifestPath = Path.Combine(registryDirectory, "registry-manifest.json");
        var manifestJson = JsonSerializer.Serialize(entries, JsonOptions);
        await File.WriteAllTextAsync(manifestPath, manifestJson, cancellationToken).ConfigureAwait(false);

        return manifestPath;
    }

    private static async Task<(bool Success, string? Error)> ExportKeyAsync(
        string key,
        string filePath,
        CancellationToken cancellationToken)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "reg.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            startInfo.ArgumentList.Add("export");
            startInfo.ArgumentList.Add(key);
            startInfo.ArgumentList.Add(filePath);
            startInfo.ArgumentList.Add("/y");

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return (false, "No se pudo iniciar reg.exe.");
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ExportTimeout);

            // Se leen ambos flujos en paralelo para evitar interbloqueos con
            // reg.exe cuando la salida supera el búfer del sistema operativo.
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                TryKill(process);
                return (false, $"reg.exe excedio el tiempo de espera de {ExportTimeout.TotalSeconds:0} s.");
            }

            var error = await stderrTask.ConfigureAwait(false);

            return process.ExitCode == 0
                ? (true, null)
                : (false, string.IsNullOrWhiteSpace(error) ? $"reg.exe terminó con código {process.ExitCode}." : error.Trim());
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Si no se puede detener, se deja que el sistema lo finalice.
        }
    }

    private static string SanitizeFileName(string key)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var chars = key.Select(c => invalidChars.Contains(c) || c == '\\' ? '_' : c).ToArray();
        return new string(chars);
    }
}
