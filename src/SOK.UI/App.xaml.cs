using System.Threading;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using SOK.Application.Abstractions;
using SOK.Application.Common;
using SOK.Application.Services;
using SOK.Domain.Abstractions;
using SOK.Infrastructure.Common;
using SOK.Infrastructure.Persistence;
using SOK.Infrastructure.Persistence.Repositories;
using SOK.Infrastructure.Windows;
using SOK.UI.Navigation;
using SOK.UI.Services;
using SOK.UI.ViewModels;

namespace SOK.UI;

/// <summary>
/// Punto de entrada de SOK. Inicializa la base de datos, registra los
/// servicios y muestra la ventana principal.
/// </summary>
public partial class App : System.Windows.Application
{
    private Mutex? _instanceMutex;
    private bool _ownsMutex;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        SokFileLog.Initialize();
        RegisterGlobalHandlers();

        if (!TryAcquireSingleInstance())
        {
            return;
        }

        try
        {
            var dbContext = new SokDbContext(SokPaths.DatabasePath);
            await dbContext.InitializeAsync().ConfigureAwait(true);

            var services = new ServiceCollection();

            services.AddSingleton(dbContext);
            services.AddSingleton<IAppPathProvider, AppPathProvider>();

            services.AddSingleton<IProfileRepository, ProfileRepository>();
            services.AddSingleton<IProfileSettingRepository, ProfileSettingRepository>();
            services.AddSingleton<IBackupRepository, BackupRepository>();
            services.AddSingleton<ILogRepository, LogRepository>();
            services.AddSingleton<ISettingsRepository, SettingsRepository>();

            services.AddSingleton<ISystemInfoProvider, SystemInfoProvider>();
            services.AddSingleton<IRegistryBackupService, RegistryBackupService>();
            services.AddSingleton<IServicesBackupService, ServicesBackupService>();
            services.AddSingleton<IRegistryRestoreService, RegistryRestoreService>();
            services.AddSingleton<ITelemetryRegistryService, TelemetryRegistryService>();
            services.AddSingleton<IServiceControlService, ServiceControlService>();
            services.AddSingleton<IMemoryProvider, MemoryProvider>();
            services.AddSingleton<IMemoryReleaseService, MemoryReleaseService>();
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<ILogService, LogService>();
            services.AddSingleton<IBackupManager, BackupManager>();
            services.AddSingleton<IBackupRetentionService, BackupRetentionService>();
            services.AddSingleton<ITelemetryManager, TelemetryManager>();
            services.AddSingleton<IServiceManager, ServiceManager>();
            services.AddSingleton<IMemoryManager, MemoryManager>();
            services.AddSingleton<IProfileManager, ProfileManager>();
            services.AddSingleton<IRestoreManager, RestoreManager>();
            services.AddSingleton<ITutorialService, TutorialService>();

            services.AddSingleton<IFileDialogService, FileDialogService>();
            services.AddSingleton<IUserDialogService, UserDialogService>();
            services.AddSingleton<ThemeService>();

            services.AddSingleton<INavigationService, NavigationService>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<DashboardViewModel>();
            services.AddSingleton<TelemetryViewModel>();
            services.AddSingleton<ServicesViewModel>();
            services.AddSingleton<MemoryViewModel>();
            services.AddSingleton<ProfilesViewModel>();
            services.AddSingleton<BackupsViewModel>();
            services.AddSingleton<TutorialViewModel>();

            Ioc.Default.ConfigureServices(services.BuildServiceProvider());

            await Ioc.Default
                .GetRequiredService<IProfileManager>()
                .EnsureDefaultSettingsAsync()
                .ConfigureAwait(true);

            await Ioc.Default
                .GetRequiredService<ThemeService>()
                .ApplySavedAsync()
                .ConfigureAwait(true);

            var window = new MainWindow
            {
                DataContext = Ioc.Default.GetRequiredService<MainViewModel>()
            };

            MainWindow = window;
            window.Show();

            await ShowTutorialOnFirstRunAsync().ConfigureAwait(true);
            StartRetention();
        }
        catch (Exception ex)
        {
            SokFileLog.Write("ERROR", "No se pudo iniciar SOK.", ex);

            MessageBox.Show(
                $"No se pudo iniciar SOK:\n\n{ex.Message}",
                "SOK — Error de inicio",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_instanceMutex is not null)
        {
            try
            {
                if (_ownsMutex)
                {
                    _instanceMutex.ReleaseMutex();
                }
            }
            catch
            {
                // Si el mutex ya no es nuestro, se libera al terminar el proceso.
            }

            _instanceMutex.Dispose();
            _instanceMutex = null;
            _ownsMutex = false;
        }

        base.OnExit(e);
    }

    /// <summary>
    /// Registra los manejadores globales antes de inicializar la base de
    /// datos, de modo que cualquier fallo del arranque quede en el archivo.
    /// </summary>
    private void RegisterGlobalHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var identifier = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

        SokFileLog.Write(
            "ERROR",
            $"Excepción no controlada en la interfaz (identificador {identifier}).",
            e.Exception);

        e.Handled = true;

        MessageBox.Show(
            $"SOK encontró un error inesperado.\n\n" +
            $"Identificador: {identifier}\n\n{e.Exception.Message}",
            "SOK — Error inesperado",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        Shutdown(1);
    }

    private static void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var exception = e.ExceptionObject as Exception;
        SokFileLog.Write(
            "ERROR",
            $"Excepción no controlada del dominio de la aplicación (terminando: {e.IsTerminating}).",
            exception);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        SokFileLog.Write("ERROR", "Excepción no observada en una tarea.", e.Exception);
        e.SetObserved();
    }

    /// <summary>
    /// Garantiza una sola instancia de SOK por equipo. Si ya existe otra,
    /// avisa al usuario y cierra esta instancia sin tocar la base de datos.
    /// </summary>
    private bool TryAcquireSingleInstance()
    {
        try
        {
            _instanceMutex = new Mutex(
                initiallyOwned: true,
                @"Global\SOK.SingleInstance",
                out var createdNew);

            if (createdNew)
            {
                _ownsMutex = true;
                return true;
            }

            _instanceMutex.Dispose();
            _instanceMutex = null;

            SokFileLog.Write("WARN", "Se intentó abrir una segunda instancia de SOK.");

            MessageBox.Show(
                "SOK ya está en ejecución.",
                "SOK",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            Shutdown(0);
            return false;
        }
        catch (Exception ex)
        {
            // Un fallo del mutex no debe impedir el uso de la aplicación.
            SokFileLog.Write("ERROR", "No se pudo crear el mutex de instancia única.", ex);
            return true;
        }
    }

    /// <summary>
    /// Aplica la retención de respaldos y bitácoras en segundo plano, sin
    /// bloquear la interfaz.
    /// </summary>
    private static void StartRetention()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Ioc.Default
                    .GetRequiredService<IBackupRetentionService>()
                    .ApplyAsync()
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                SokFileLog.Write("ERROR", "No se pudo aplicar la retención automática.", ex);
            }
        });
    }

    /// <summary>
    /// Abre el tutorial automáticamente la primera vez que se ejecuta la
    /// aplicación. La marca se guarda al completar o saltar la guía.
    /// </summary>
    private static async Task ShowTutorialOnFirstRunAsync()
    {
        try
        {
            var settings = Ioc.Default.GetRequiredService<ISettingsRepository>();
            var completed = await settings
                .GetAsync(TutorialViewModel.TutorialCompletedKey)
                .ConfigureAwait(true);

            if (!string.Equals(completed?.Value, "true", StringComparison.OrdinalIgnoreCase))
            {
                Ioc.Default
                    .GetRequiredService<INavigationService>()
                    .RequestNavigation("Tutorial");
            }
        }
        catch
        {
            // Si la configuración no se puede leer, la aplicación sigue
            // funcionando y el tutorial queda disponible en el menú.
        }
    }
}
