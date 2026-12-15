using System.Globalization;
using System.Windows.Media;
using System.Xml.Linq;
using Xunit;

namespace SOK.UI.Tests.Styles;

/// <summary>
/// Comprueba que las paletas de los dos temas mantengan el mismo contrato de
/// claves y que los textos sobre fondos de acento y de éxito cumplan el
/// contraste mínimo de accesibilidad (WCAG AA, 4.5:1).
/// </summary>
public sealed class ThemeTokensTests
{
    private static readonly XNamespace Presentation =
        "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    private static readonly XNamespace Xaml =
        "http://schemas.microsoft.com/winfx/2006/xaml";

    public static TheoryData<string> Themes => new() { "Light", "Dark" };

    [Theory]
    [MemberData(nameof(Themes))]
    public void LosTemasDefinenLasMismasClaves(string theme)
    {
        var keys = ReadKeys(LoadTheme(theme));

        var reference = ReadKeys(LoadTheme("Light"));

        Assert.Equal(reference.OrderBy(key => key), keys.OrderBy(key => key));
        Assert.Contains("AccentForegroundColor", keys);
        Assert.Contains("SuccessForegroundColor", keys);
        Assert.Contains("SwitchThumbColor", keys);
    }

    private static HashSet<string> ReadKeys(XDocument document) =>
        document
            .Descendants()
            .Select(GetKey)
            .Where(key => key is not null)
            .Select(key => key!)
            .ToHashSet();

    [Theory]
    [MemberData(nameof(Themes))]
    public void ElTextoDelAcentoYDelExitoCumpleContrasteAa(string theme)
    {
        var document = LoadTheme(theme);

        AssertContrast(document, "AccentForegroundColor", "AccentColor", minimum: 4.5);
        AssertContrast(document, "SuccessForegroundColor", "SuccessColor", minimum: 4.5);
        AssertContrast(document, "TextPrimaryColor", "CardColor", minimum: 7.0);
        AssertContrast(document, "TextSecondaryColor", "CardColor", minimum: 4.5);
    }

    private static void AssertContrast(
        XDocument document,
        string foregroundKey,
        string backgroundKey,
        double minimum)
    {
        var ratio = ContrastRatio(
            ReadColor(document, foregroundKey),
            ReadColor(document, backgroundKey));

        Assert.True(
            ratio >= minimum,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Contraste insuficiente entre {foregroundKey} y {backgroundKey}: {ratio:0.00}:1 (mínimo {minimum:0.0}:1)"));
    }

    private static double ContrastRatio(Color first, Color second)
    {
        var lighter = Math.Max(Luminance(first), Luminance(second));
        var darker = Math.Min(Luminance(first), Luminance(second));

        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            var normalized = value / 255d;
            return normalized <= 0.03928
                ? normalized / 12.92
                : Math.Pow((normalized + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color.R)) +
               (0.7152 * Channel(color.G)) +
               (0.0722 * Channel(color.B));
    }

    private static Color ReadColor(XDocument document, string key)
    {
        var value = document
            .Descendants()
            .First(element => GetKey(element) == key)
            .Value
            .Trim();

        return (Color)ColorConverter.ConvertFromString(value);
    }

    private static XDocument LoadTheme(string theme)
    {
        var path = Path.Combine(
            FindRepositoryRoot(),
            "src",
            "SOK.UI",
            "Styles",
            "Themes",
            theme + ".xaml");

        return XDocument.Load(path);
    }

    private static string? GetKey(XElement element) =>
        element.Attribute(Xaml + "Key")?.Value;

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
}
