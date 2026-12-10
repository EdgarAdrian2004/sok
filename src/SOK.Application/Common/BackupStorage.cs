namespace SOK.Application.Common;

/// <summary>
/// Operaciones de borrado de archivos de respaldo con guardas para no salir
/// del directorio administrado por SOK. El borrado es best-effort.
/// </summary>
internal static class BackupStorage
{
    /// <summary>
    /// Elimina la carpeta que contiene el archivo de respaldo, siempre que
    /// esté dentro de <paramref name="backupRoot"/>. Si el archivo está
    /// directamente en la raíz, se elimina solo el archivo.
    /// </summary>
    public static void TryDelete(string backupFilePath, string backupRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(backupFilePath) || string.IsNullOrWhiteSpace(backupRoot))
            {
                return;
            }

            var root = Path.GetFullPath(backupRoot);
            var file = Path.GetFullPath(backupFilePath);

            if (!IsInside(file, root))
            {
                return;
            }

            var directory = Path.GetDirectoryName(file);

            if (!string.IsNullOrWhiteSpace(directory) &&
                !string.Equals(directory, root, StringComparison.OrdinalIgnoreCase) &&
                IsInside(directory, root))
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }

                return;
            }

            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
        catch
        {
            // Un fallo de borrado no debe interrumpir la retención ni la UI.
        }
    }

    private static bool IsInside(string path, string root)
    {
        var prefix = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;

        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
