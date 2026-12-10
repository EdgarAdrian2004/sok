using System.Windows.Controls;
using SOK.UI.Navigation;
using Xunit;

namespace SOK.UI.Tests.Navigation;

public sealed class NavigationServiceTests
{
    [Fact]
    public void GetView_ResuelveYCacheaLaVista()
    {
        RunOnSta(() =>
        {
            var created = 0;
            var navigation = new NavigationService(_ =>
            {
                created++;
                return new Border();
            });

            var first = navigation.GetView("Dashboard");
            var second = navigation.GetView("Dashboard");

            Assert.Same(first, second);
            Assert.Equal(1, created);
        });
    }

    [Fact]
    public void GetView_ModuloDesconocido_Lanza()
    {
        var navigation = new NavigationService();

        Assert.Throws<ArgumentOutOfRangeException>(() => navigation.GetView("Otro"));
    }

    [Fact]
    public void RequestNavigation_PropagaLaClave()
    {
        var navigation = new NavigationService(_ => throw new InvalidOperationException());
        string? received = null;
        navigation.NavigationRequested += (_, key) => received = key;

        navigation.RequestNavigation("Memory");

        Assert.Equal("Memory", received);
    }

    [Fact]
    public void MenuItems_IncluyeLosModulosEsperados()
    {
        var navigation = new NavigationService(_ => throw new InvalidOperationException());

        var keys = navigation.MenuItems.Select(item => item.Key).ToList();

        Assert.Equal(7, keys.Count);
        Assert.Contains("Dashboard", keys);
        Assert.Contains("Tutorial", keys);
    }

    private static void RunOnSta(Action action)
    {
        Exception? captured = null;

        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (captured is not null)
        {
            throw new Xunit.Sdk.XunitException(captured.ToString());
        }
    }
}
