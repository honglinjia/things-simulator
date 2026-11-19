using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using ThingsSimulator.UI.ViewModels;
using ThingsSimulator.UI.Views;

namespace ThingsSimulator.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainViewModel = Program.Services.GetRequiredService<MainWindowViewModel>();
            mainViewModel.RestoreLastSession();
            desktop.MainWindow = new MainWindow { DataContext = mainViewModel };
            desktop.Exit += (_, _) => mainViewModel.SaveSnapshot();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
