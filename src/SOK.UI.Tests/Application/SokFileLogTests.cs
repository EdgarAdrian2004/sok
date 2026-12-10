using SOK.Application.Common;
using Xunit;

namespace SOK.UI.Tests.Application;

public sealed class SokFileLogTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(
        Path.GetTempPath(),
        "sok-filelog-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Write_EscribeElNivelYMensajeEnElArchivoDiario()
    {
        SokFileLog.Initialize(_tempRoot);

        SokFileLog.Write("WARN", "Mensaje de prueba");

        var file = Assert.Single(Directory.GetFiles(_tempRoot, "sok-*.log"));
        var content = File.ReadAllText(file);

        Assert.Contains("[WARN] Mensaje de prueba", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_DirectorioInvalido_NoLanzaExcepcion()
    {
        Directory.CreateDirectory(_tempRoot);
        var filePath = Path.Combine(_tempRoot, "archivo.txt");
        File.WriteAllText(filePath, "no es un directorio");

        SokFileLog.Initialize(filePath);

        var exception = Record.Exception(
            () => SokFileLog.Write("ERROR", "Fallo controlado", new InvalidOperationException("boom")));

        Assert.Null(exception);

        SokFileLog.Initialize(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }
}
