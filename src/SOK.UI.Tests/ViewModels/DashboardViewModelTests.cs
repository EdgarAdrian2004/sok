using Moq;
using SOK.Application.Abstractions;
using SOK.Application.DTOs;
using SOK.UI.ViewModels;
using Xunit;

namespace SOK.UI.Tests.ViewModels;

public sealed class DashboardViewModelTests
{
    [Fact]
    public void Start_EsIdempotenteYActivaElTemporizador()
    {
        using var viewModel = CreateViewModel();

        viewModel.Start();
        viewModel.Start();

        Assert.True(viewModel.IsActive);
        Assert.True(viewModel.IsTimerRunning);
    }

    [Fact]
    public void Stop_DetieneElTemporizador()
    {
        using var viewModel = CreateViewModel();

        viewModel.Start();
        viewModel.Stop();

        Assert.False(viewModel.IsActive);
        Assert.False(viewModel.IsTimerRunning);
    }

    [Fact]
    public async Task RefreshNow_ActualizaLasMetricasDelPanel()
    {
        using var viewModel = CreateViewModel();

        await viewModel.RefreshNowCommand.ExecuteAsync(null);

        Assert.Equal("10 %", viewModel.CpuUsageText);
        Assert.Contains("16.0", viewModel.RamUsageText, StringComparison.Ordinal);
        Assert.Equal("Windows 11 Pro", viewModel.OsName);
        Assert.Contains("2 h", viewModel.UptimeText, StringComparison.Ordinal);
    }

    private static DashboardViewModel CreateViewModel()
    {
        var provider = new Mock<ISystemInfoProvider>();
        provider
            .Setup(p => p.GetSnapshotAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SystemSnapshot(
                "Windows 11 Pro",
                "Procesador de prueba",
                "EQUIPO",
                10,
                16L * 1024 * 1024 * 1024,
                8L * 1024 * 1024 * 1024,
                512L * 1024 * 1024 * 1024,
                256L * 1024 * 1024 * 1024,
                TimeSpan.FromHours(2)));

        var backups = new Mock<IBackupManager>();
        var logs = new Mock<ILogService>();

        return new DashboardViewModel(provider.Object, backups.Object, logs.Object);
    }
}
