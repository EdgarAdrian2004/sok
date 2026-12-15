using System.Windows;
using SOK.Domain.Abstractions;

namespace SOK.UI.Services;

/// <summary>
/// Administra el tema visual (claro/oscuro) de la aplicación y lo persiste
/// en la configuración.
/// </summary>
public sealed class ThemeService : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    private const string SettingKey = "Theme";

    private readonly ISettingsRepository _settings;
    private readonly bool _applyResources;
    private Task _pendingSave = Task.CompletedTask;

    public ThemeService(ISettingsRepository settings)
        : this(settings, applyResources: true)
    {
    }

    internal ThemeService(ISettingsRepository settings, bool applyResources)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _applyResources = applyResources;
    }

    private string _currentTheme = "Dark";

    public string CurrentTheme
    {
        get => _currentTheme;
        private set
        {
            if (SetProperty(ref _currentTheme, value))
            {
                OnPropertyChanged(nameof(IsDark));
                OnPropertyChanged(nameof(ToggleLabel));
                OnPropertyChanged(nameof(ToggleIconKey));
            }
        }
    }

    public bool IsDark => string.Equals(CurrentTheme, "Dark", StringComparison.OrdinalIgnoreCase);

    public string ToggleLabel => IsDark ? "Tema claro" : "Tema oscuro";

    /// <summary>Clave del icono que representa la acción de cambio de tema.</summary>
    public string ToggleIconKey => IsDark ? "IconSun" : "IconMoon";

    /// <summary>Última escritura del tema; se expone para las pruebas.</summary>
    internal Task PendingSaveTask => _pendingSave;

    /// <summary>
    /// Aplica el tema guardado (o el predeterminado oscuro) sin persistir.
    /// Se espera desde el arranque para no bloquear el hilo de la interfaz.
    /// </summary>
    public async Task ApplySavedAsync(CancellationToken cancellationToken = default)
    {
        string theme;

        try
        {
            var setting = await _settings
                .GetAsync(SettingKey, cancellationToken)
                .ConfigureAwait(true);

            theme = string.IsNullOrWhiteSpace(setting?.Value) ? "Dark" : setting.Value;
        }
        catch
        {
            theme = "Dark";
        }

        Apply(theme, persist: false);
    }

    public void Apply(string theme, bool persist = true)
    {
        theme = theme.Equals("Light", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";

        if (_applyResources)
        {
            var dictionaries = System.Windows.Application.Current.Resources.MergedDictionaries;
            var toRemove = dictionaries
                .Where(d => d.Source is not null &&
                            d.Source.OriginalString.Contains("/Themes/", StringComparison.OrdinalIgnoreCase))
                .ToList();
            foreach (var dictionary in toRemove)
            {
                dictionaries.Remove(dictionary);
            }

            var uri = new Uri($"Styles/Themes/{theme}.xaml", UriKind.Relative);
            dictionaries.Add(new ResourceDictionary { Source = uri });
        }

        CurrentTheme = theme;

        if (persist)
        {
            _pendingSave = PersistAsync(theme);
        }
    }

    public void Toggle() => Apply(IsDark ? "Light" : "Dark");

    private async Task PersistAsync(string theme)
    {
        try
        {
            await _settings
                .SetAsync(SettingKey, theme)
                .ConfigureAwait(false);
        }
        catch
        {
            // La persistencia no debe interrumpir el cambio visual.
        }
    }
}
