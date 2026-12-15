using System.Windows;
using System.Windows.Documents;

namespace SOK.UI.Services;

/// <summary>
/// Acceso centralizado a los recursos del tema activo. Los documentos que se
/// construyen en código (por ejemplo, el Markdown del tutorial) usan referencias
/// dinámicas para que el cambio entre tema claro y oscuro se aplique sin
/// reconstruir el documento.
/// </summary>
internal static class ThemeResourceHelper
{
    /// <summary>Vincula una propiedad del elemento con una clave del tema.</summary>
    public static void SetBrush(
        FrameworkContentElement element,
        DependencyProperty property,
        string key)
        => element.SetResourceReference(property, key);
}
