using Moq;
using SOK.Domain.Abstractions;
using SOK.Domain.Entities;
using SOK.UI.Services;
using Xunit;

namespace SOK.UI.Tests.Services;

public sealed class ThemeServiceTests
{
    [Fact]
    public async Task ApplySavedAsync_CargaLightSinPersistir()
    {
        var settings = new Mock<ISettingsRepository>();
        settings
            .Setup(repository => repository.GetAsync("Theme", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Setting { Key = "Theme", Value = "Light" });

        var service = new ThemeService(settings.Object, applyResources: false);

        await service.ApplySavedAsync();

        Assert.Equal("Light", service.CurrentTheme);
        Assert.False(service.IsDark);
        settings.Verify(
            repository => repository.SetAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ApplySavedAsync_SinValor_UsaElTemaOscuro()
    {
        var settings = new Mock<ISettingsRepository>();
        settings
            .Setup(repository => repository.GetAsync("Theme", It.IsAny<CancellationToken>()))
            .ReturnsAsync((Setting?)null);

        var service = new ThemeService(settings.Object, applyResources: false);

        await service.ApplySavedAsync();

        Assert.True(service.IsDark);
        Assert.Equal("Dark", service.CurrentTheme);
    }

    [Fact]
    public async Task Toggle_PersisteElNuevoTema()
    {
        var settings = new Mock<ISettingsRepository>();
        settings
            .Setup(repository => repository.GetAsync("Theme", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Setting { Key = "Theme", Value = "Light" });
        settings
            .Setup(repository => repository.SetAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var service = new ThemeService(settings.Object, applyResources: false);
        await service.ApplySavedAsync();

        service.Toggle();
        await service.PendingSaveTask;

        Assert.True(service.IsDark);
        settings.Verify(
            repository => repository.SetAsync(
                "Theme",
                "Dark",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
