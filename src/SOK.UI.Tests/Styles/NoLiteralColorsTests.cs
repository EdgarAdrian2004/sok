using System.Text.RegularExpressions;
using Xunit;

namespace SOK.UI.Tests.Styles;

/// <summary>
/// Impide que las vistas y los estilos vuelvan a fijar colores literales. Todo
/// color debe provenir de una clave del tema para que el cambio entre tema
/// claro y oscuro se aplique correctamente.
/// </summary>
public sealed partial class NoLiteralColorsTests
{
    [Fact]
    public void LasVistasYLosEstilosNoFijanColoresLiterales()
    {
        var offenders = new List<string>();

        foreach (var file in EnumerateXamlFiles())
        {
            var relative = Path.GetRelativePath(FindRepositoryRoot(), file);
            var lines = File.ReadAllLines(file);

            for (var index = 0; index < lines.Length; index++)
            {
                var match = LiteralColor().Match(lines[index]);
                if (match.Success)
                {
                    offenders.Add($"{relative}:{index + 1} → {match.Value}");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "Se encontraron colores literales en XAML:" + Environment.NewLine +
            string.Join(Environment.NewLine, offenders));
    }

    private static IEnumerable<string> EnumerateXamlFiles()
    {
        var root = Path.Combine(FindRepositoryRoot(), "src", "SOK.UI");

        return Directory
            .EnumerateFiles(root, "*.xaml", SearchOption.AllDirectories)
            .Where(file => !file.Contains(@"\obj\", StringComparison.OrdinalIgnoreCase))
            .Where(file => !file.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase))
            .Where(file => !file.Contains(@"\Styles\Themes\", StringComparison.OrdinalIgnoreCase));
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SOK.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("No se encontró la solución SOK.sln.");
    }

    [GeneratedRegex(
        "(Foreground|Background|Fill|Stroke|BorderBrush)=\"(#[0-9A-Fa-f]{3,8}|White|Black)\"",
        RegexOptions.IgnoreCase)]
    private static partial Regex LiteralColor();
}
