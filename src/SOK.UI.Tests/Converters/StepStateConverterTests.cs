using System.Globalization;
using SOK.UI.Converters;
using Xunit;

namespace SOK.UI.Tests.Converters;

public sealed class StepStateConverterTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData(1, 2, StepStateConverter.Completed)]
    [InlineData(3, 2, StepStateConverter.Current)]
    [InlineData(4, 2, StepStateConverter.Pending)]
    [InlineData(1, 0, StepStateConverter.Current)]
    public void Convert_DevuelveElEstadoSemanticoDelPaso(int order, int current, string expected)
    {
        var converter = new StepStateConverter();

        var state = converter.Convert(new object[] { order, current }, typeof(string), null!, Culture);

        Assert.Equal(expected, state);
    }

    [Fact]
    public void Convert_ConValoresInvalidos_DevuelvePendiente()
    {
        var converter = new StepStateConverter();

        var state = converter.Convert(new object[] { "uno", 2 }, typeof(string), null!, Culture);

        Assert.Equal(StepStateConverter.Pending, state);
    }

    [Theory]
    [InlineData(1, 2, "\u2713")]
    [InlineData(3, 2, "03")]
    [InlineData(8, 2, "08")]
    public void Texto_DevuelveMarcaONumeroDeDosDigitos(int order, int current, string expected)
    {
        var converter = new StepStateToTextConverter();

        var text = converter.Convert(new object[] { order, current }, typeof(string), null!, Culture);

        Assert.Equal(expected, text);
    }
}
