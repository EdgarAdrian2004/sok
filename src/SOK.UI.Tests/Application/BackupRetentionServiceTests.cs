using Moq;
using SOK.Application.Abstractions;
using SOK.Application.Services;
using SOK.Domain.Abstractions;
using SOK.Domain.Entities;
using SOK.Domain.Enums;
using Xunit;

namespace SOK.UI.Tests.Application;

public sealed class BackupRetentionServiceTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(
        Path.GetTempPath(),
        "sok-retention-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ApplyAsync_ConservaLosMasRecientesYBorraFilasYCarpetas()
    {
        var backupRoot = Path.Combine(_tempRoot, "Backups");
        Directory.CreateDirectory(backupRoot);

        var oldest = CreateBackup(1, "antiguo", backupRoot, DateTime.Now.AddDays(-3));
        var middle = CreateBackup(2, "medio", backupRoot, DateTime.Now.AddDays(-2));
        var newest = CreateBackup(3, "reciente", backupRoot, DateTime.Now.AddDays(-1));

        var repository = new Mock<IBackupRepository>();
        repository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Backup> { oldest, middle, newest });

        var deleted = new List<int>();
        repository
            .Setup(r => r.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Callback<int, CancellationToken>((id, _) => deleted.Add(id))
            .Returns(Task.CompletedTask);

        var logs = new Mock<ILogRepository>();
        logs
            .Setup(r => r.GetSinceAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LogEntry>());
        logs
            .Setup(r => r.DeleteOlderThanAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var settings = CreateSettingsMock(backupCount: 2, logDays: 90);
        var paths = new Mock<IAppPathProvider>();
        paths.SetupGet(p => p.BackupDirectory).Returns(backupRoot);

        var retention = new BackupRetentionService(
            repository.Object,
            logs.Object,
            settings.Object,
            paths.Object,
            new Mock<ILogService>().Object);

        var result = await retention.ApplyAsync();

        Assert.Equal(1, result);
        Assert.Equal(new[] { oldest.Id }, deleted);
        Assert.False(Directory.Exists(Path.GetDirectoryName(oldest.FilePath)));
        Assert.True(Directory.Exists(Path.GetDirectoryName(middle.FilePath)));
        Assert.True(Directory.Exists(Path.GetDirectoryName(newest.FilePath)));

        logs.Verify(
            r => r.DeleteOlderThanAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ApplyAsync_NuncaBorraArchivosFueraDelDirectorioDeRespaldos()
    {
        var backupRoot = Path.Combine(_tempRoot, "Backups");
        var outsideRoot = Path.Combine(_tempRoot, "Fuera");
        Directory.CreateDirectory(backupRoot);
        Directory.CreateDirectory(outsideRoot);

        var outsideFile = Path.Combine(outsideRoot, "importante.json");
        await File.WriteAllTextAsync(outsideFile, "{}");

        var outside = new Backup
        {
            Id = 1,
            Name = "Fuera",
            BackupType = BackupType.Completo,
            FilePath = outsideFile,
            HashSha256 = new string('0', 64),
            CreatedAt = DateTime.Now.AddDays(-2)
        };

        var inside = CreateBackup(2, "seguro", backupRoot, DateTime.Now.AddDays(-1));

        var repository = new Mock<IBackupRepository>();
        repository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Backup> { outside, inside });
        repository
            .Setup(r => r.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var logs = new Mock<ILogRepository>();
        logs
            .Setup(r => r.GetSinceAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LogEntry>());
        logs
            .Setup(r => r.DeleteOlderThanAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var paths = new Mock<IAppPathProvider>();
        paths.SetupGet(p => p.BackupDirectory).Returns(backupRoot);

        var retention = new BackupRetentionService(
            repository.Object,
            logs.Object,
            CreateSettingsMock(backupCount: 1, logDays: 90).Object,
            paths.Object,
            new Mock<ILogService>().Object);

        await retention.ApplyAsync();

        Assert.True(File.Exists(outsideFile));

        repository.Verify(
            r => r.DeleteAsync(1, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static Backup CreateBackup(int id, string name, string backupRoot, DateTime createdAt)
    {
        var directory = Path.Combine(backupRoot, name);
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "backup-manifest.json");
        File.WriteAllText(file, "{}");

        return new Backup
        {
            Id = id,
            Name = name,
            BackupType = BackupType.Completo,
            FilePath = file,
            HashSha256 = new string('0', 64),
            CreatedAt = createdAt
        };
    }

    private static Mock<ISettingsRepository> CreateSettingsMock(int backupCount, int logDays)
    {
        var settings = new Mock<ISettingsRepository>();
        settings
            .Setup(r => r.GetAsync(BackupRetentionService.BackupCountKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Setting
            {
                Key = BackupRetentionService.BackupCountKey,
                Value = backupCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            });
        settings
            .Setup(r => r.GetAsync(BackupRetentionService.LogDaysKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Setting
            {
                Key = BackupRetentionService.LogDaysKey,
                Value = logDays.ToString(System.Globalization.CultureInfo.InvariantCulture)
            });
        return settings;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }
}
