using Microsoft.UI.Xaml;
using StarlightCode.Services;

namespace StarlightCode;

public partial class App : Application
{
    private Window? _window;

    public static AppServices Services { get; private set; } = null!;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        ThemePalette palette = new();
        Resources["Palette"] = palette;
        Services = new AppServices(palette);
        _window = new MainWindow(Services);
        _window.Activate();
    }
}
