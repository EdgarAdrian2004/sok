using Xunit;

namespace SOK.UI.Tests.Styles;

/// <summary>
/// Comprueba que los interruptores que se repiten en una lista expongan un
/// nombre accesible propio. Sin él, un lector de pantalla anunciaría
/// «Deshabilitar» decenas de veces sin indicar a qué elemento pertenece.
/// </summary>
public sealed class AccessibleNamesTests
{
    [Theory]
    [InlineData("TelemetryView.xaml")]
    [InlineData("ServicesView.xaml")]
    public void LosInterruptoresDeListaTienenNombreAccesible(string fileName)
    {
        var path = Path.Combine(
            FindRepositoryRoot(),
            "src",
            "SOK.UI",
            "Views",
            fileName);

        var markup = File.ReadAllText(path);

        var switches = markup
            .Split("<CheckBox", StringSplitOptions.None)
            .Skip(1)
            .Where(chunk => chunk.Contains("SokToggleSwitch", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(switches);
        Assert.All(
            switches,
            chunk => Assert.Contains("AutomationProperties.Name=", chunk));
    }

    [Fact]
    public void LosMensajesDeEstadoSonRegionesVivas()
    {
        var views = new[]
        {
            "DashboardView.xaml",
            "TelemetryView.xaml",
            "ServicesView.xaml",
            "MemoryView.xaml",
            "BackupsView.xaml",
            "ProfilesView.xaml",
            "TutorialView.xaml"
        };

        foreach (var view in views)
        {
            var path = Path.Combine(
                FindRepositoryRoot(),
                "src",
                "SOK.UI",
                "Views",
                view);

            var markup = File.ReadAllText(path);

            Assert.True(
                markup.Contains("Text=\"{Binding StatusMessage}\"", StringComparison.Ordinal),
                $"{view} no muestra el mensaje de estado.");

            Assert.True(
                markup.Contains("AutomationProperties.LiveSetting=\"Polite\"", StringComparison.Ordinal),
                $"{view} no anuncia los cambios del mensaje de estado.");
        }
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
}
