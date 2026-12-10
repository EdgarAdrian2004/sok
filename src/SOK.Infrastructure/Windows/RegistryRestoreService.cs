using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using SOK.Application.Abstractions;
using SOK.Application.Common;
using SOK.Application.DTOs;

namespace SOK.Infrastructure.Windows;

/// <summary>
/// Importa los archivos <c>.reg</c> de un manifiesto de respaldo con
/// <c>reg.exe</c>. Verifica el SHA-256 de cada archivo antes de importarlo y
/// devuelve el estado anterior con fidelidad: elimina las claves que no
/// existian al respaldar y los valores gestionados por SOK que tampoco
/// existian, sin tocar valores ajenos al catalogo.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class RegistryRestoreService : IRegistryRestoreService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly TimeSpan ImportTimeout = TimeSpan.FromSeconds(30);

    public async Task<RegistryRestoreOutcome> RestoreFromManifestAsync(
        string registryManifestPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(registryManifestPath);

        if (!File.Exists(registryManifestPath))
        {
            throw new FileNotFoundException(
                "No se encontró el manifiesto del respaldo de registro.",
                registryManifestPath);
        }

        var json = await File
            .ReadAllTextAsync(registryManifestPath, cancellationToken)
            .ConfigureAwait(false);

        var entries = JsonSerializer.Deserialize<List<RegistryBackupEntryDto>>(json, JsonOptions)
                      ?? new List<RegistryBackupEntryDto>();

        var registryDirectory = Path.GetDirectoryName(registryManifestPath)
                                ?? throw new InvalidOperationException(
                                    "No se pudo determinar la carpeta del manifiesto de registro.");

        var restored = 0;
        var skipped = 0;
        var prunedValues = 0;
        var deletedKeys = 0;
        var failures = new List<string>();
        var warnings = new List<string>();
        var legacyWarned = false;

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(entry.Key))
            {
                continue;
            }

            // La clave no existia al respaldar: fue creada despues (por SOK o
            // por otro proceso). Se elimina solo si es una clave gestionada
            // y no pertenece a la rama de servicios del sistema.
            if (!entry.KeyExisted)
            {
                if (RegistryPathHelper.IsServiceKey(entry.Key) || !IsManagedKey(entry.Key))
                {
                    warnings.Add(
                        $"{entry.Key}: la clave no existía al respaldar y no se eliminó por seguridad.");
                    skipped++;
                    continue;
                }

                if (RegistryPathHelper.DeleteKey(entry.Key))
                {
                    deletedKeys++;
                }
                else
                {
                    failures.Add($"{entry.Key}: no se pudo eliminar la clave creada después del respaldo.");
                }

                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.FileName))
            {
                // Manifiesto de la version 1 sin nombre de archivo.
                skipped++;
                continue;
            }

            var filePath = Path.Combine(registryDirectory, entry.FileName);

            if (!File.Exists(filePath))
            {
                failures.Add($"{entry.Key}: no se encontró {entry.FileName}.");
                continue;
            }

            if (!string.IsNullOrWhiteSpace(entry.HashSha256))
            {
                var hash = await Sha256Helper
                    .ComputeFileHashAsync(filePath, cancellationToken)
                    .ConfigureAwait(false);

                if (!string.Equals(hash, entry.HashSha256, StringComparison.OrdinalIgnoreCase))
                {
                    failures.Add($"{entry.Key}: el hash de {entry.FileName} no coincide.");
                    continue;
                }
            }

            var (success, error) = await ImportAsync(filePath, cancellationToken).ConfigureAwait(false);
            if (success)
            {
                restored++;
            }
            else
            {
                failures.Add($"{entry.Key}: {error}");
                continue;
            }

            if (entry.ValueNames is null)
            {
                if (!legacyWarned)
                {
                    warnings.Add(
                        "El manifiesto no registró los valores del respaldo; " +
                        "no se eliminaron valores creados después del respaldo.");
                    legacyWarned = true;
                }

                continue;
            }

            foreach (var valueName in GetManagedValueNames(entry.Key))
            {
                if (entry.ValueNames.Contains(valueName, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!RegistryPathHelper.ValueExists(entry.Key, valueName))
                {
                    continue;
                }

                if (RegistryPathHelper.DeleteValue(entry.Key, valueName))
                {
                    prunedValues++;
                }
                else
                {
                    failures.Add($"{entry.Key}: no se pudo eliminar el valor «{valueName}».");
                }
            }
        }

        return new RegistryRestoreOutcome(
            restored,
            skipped,
            failures,
            prunedValues,
            deletedKeys,
            warnings);
    }

    /// <summary>
    /// Nombres de los valores que el catalogo de SOK gestiona en la clave
    /// indicada. Solo esos valores se consideran para la limpieza.
    /// </summary>
    private static IReadOnlySet<string> GetManagedValueNames(string key) =>
        TelemetryCatalog.CreateDefinitions()
            .Where(definition => string.Equals(definition.RegistryPath, key, StringComparison.OrdinalIgnoreCase))
            .Select(definition => definition.ValueName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsManagedKey(string key) =>
        TelemetryCatalog.CreateDefinitions()
            .Any(definition => string.Equals(definition.RegistryPath, key, StringComparison.OrdinalIgnoreCase))
        || RegistryBackupService.RegistryKeys
            .Any(known => string.Equals(known, key, StringComparison.OrdinalIgnoreCase));

    private static async Task<(bool Success, string? Error)> ImportAsync(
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

            startInfo.ArgumentList.Add("import");
            startInfo.ArgumentList.Add(filePath);

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return (false, "No se pudo iniciar reg.exe.");
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ImportTimeout);

            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                TryKill(process);
                return (false, $"reg.exe excedio el tiempo de espera de {ImportTimeout.TotalSeconds:0} s.");
            }

            var error = await stderrTask.ConfigureAwait(false);

            return process.ExitCode == 0
                ? (true, null)
                : (false, string.IsNullOrWhiteSpace(error)
                    ? $"reg.exe terminó con código {process.ExitCode}."
                    : error.Trim());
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
}
