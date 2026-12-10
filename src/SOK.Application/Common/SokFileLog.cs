using System.Globalization;

namespace SOK.Application.Common;

/// <summary>
/// Bitácora de archivo de SOK. Escribe una línea por evento en
/// <c>sok-yyyyMMdd.log</c> dentro de <c>%LOCALAPPDATA%\SOK\logs</c>. La
/// escritura es best-effort: ningún fallo del archivo debe tumbar la app.
/// </summary>
public static class SokFileLog
{
    private const int RetentionDays = 90;

    private static readonly object Sync = new();
    private static string? _directory;

    /// <summary>
    /// Prepara el directorio de bitácoras y elimina los archivos que superan
    /// la retención. Si no se indica un directorio, se usa el de SOK.
    /// </summary>
    public static void Initialize(string? directory = null)
    {
        var target = string.IsNullOrWhiteSpace(directory)
            ? Path.Combine(SokPaths.AppDataDirectory, "logs")
            : directory.Trim();

        lock (Sync)
        {
            _directory = target;

            try
            {
                Directory.CreateDirectory(target);
                DeleteOldFiles(target);
            }
            catch
            {
                // La bitácora en archivo nunca debe impedir el arranque.
            }
        }
    }

    /// <summary>
    /// Escribe un evento con el formato
    /// <c>yyyy-MM-dd HH:mm:ss.fff [NIVEL] mensaje</c>. Si la bitácora no se
    /// inicializó, el evento se descarta.
    /// </summary>
    public static void Write(string level, string message, Exception? exception = null)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        lock (Sync)
        {
            if (string.IsNullOrWhiteSpace(_directory))
            {
                return;
            }

            try
            {
                var now = DateTime.Now;
                var path = Path.Combine(
                    _directory,
                    $"sok-{now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");

                var line = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}",
                    now,
                    level,
                    message);

                if (exception is not null)
                {
                    line += Environment.NewLine + exception;
                }

                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch
            {
                // Best-effort: un fallo de escritura se ignora.
            }
        }
    }

    private static void DeleteOldFiles(string directory)
    {
        var cutoff = DateTime.Now.AddDays(-RetentionDays);

        foreach (var file in Directory.EnumerateFiles(directory, "sok-*.log"))
        {
            try
            {
                if (File.GetLastWriteTime(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
            catch
            {
                // Si un archivo no se puede borrar, se conserva.
            }
        }
    }
}
