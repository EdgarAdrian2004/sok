using System.Xml.Linq;
using Xunit;

namespace SOK.UI.Tests.Assets;

/// <summary>
/// Comprueba que el icono del producto se declare en el ejecutable, en la
/// ventana principal y en el instalador, y que conserve los tamaños que
/// Windows usa en la barra de tareas, el escritorio y el Explorador.
/// </summary>
public sealed class ApplicationIconTests
{
    [Fact]
    public void ElEjecutableDeclaraUnIconoMultirresolucion()
    {
        var root = FindRepositoryRoot();
        var uiDirectory = Path.Combine(root, "src", "SOK.UI");
        var project = XDocument.Load(Path.Combine(uiDirectory, "SOK.UI.csproj"));

        var applicationIcon = project
            .Descendants("ApplicationIcon")
            .Select(element => element.Value.Trim())
            .SingleOrDefault();

        Assert.Equal(@"Assets\sok.ico", applicationIcon);

        var iconPath = Path.Combine(
            uiDirectory,
            applicationIcon!.Replace('\\', Path.DirectorySeparatorChar));

        Assert.True(File.Exists(iconPath), $"No existe el icono {iconPath}.");

        var bytes = File.ReadAllBytes(iconPath);

        Assert.Equal(0, BitConverter.ToUInt16(bytes, 0));
        Assert.Equal(1, BitConverter.ToUInt16(bytes, 2));

        var frameCount = BitConverter.ToUInt16(bytes, 4);
        var sizes = Enumerable
            .Range(0, frameCount)
            .Select(index =>
            {
                var offset = 6 + (index * 16);
                var width = bytes[offset] == 0 ? 256 : bytes[offset];
                var height = bytes[offset + 1] == 0 ? 256 : bytes[offset + 1];
                return (Width: width, Height: height);
            })
            .ToHashSet();

        Assert.Contains((16, 16), sizes);
        Assert.Contains((32, 32), sizes);
        Assert.Contains((48, 48), sizes);
        Assert.Contains((256, 256), sizes);
    }

    [Fact]
    public void LaVentanaYElInstaladorUsanElMismoIcono()
    {
        var root = FindRepositoryRoot();

        var window = File.ReadAllText(
            Path.Combine(root, "src", "SOK.UI", "MainWindow.xaml"));
        Assert.Contains("Icon=\"Assets/sok.ico\"", window, StringComparison.Ordinal);

        var installer = File.ReadAllText(
            Path.Combine(root, "installer", "SOK.iss"));
        Assert.Contains(
            "SetupIconFile=..\\src\\SOK.UI\\Assets\\sok.ico",
            installer,
            StringComparison.Ordinal);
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
