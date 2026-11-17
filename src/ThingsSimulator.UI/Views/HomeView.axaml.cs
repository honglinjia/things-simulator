using Avalonia.Controls;
using Avalonia.Interactivity;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.UI.ViewModels;

namespace ThingsSimulator.UI.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
    }

    /// <summary>Hero 主按钮：打开 104 主站（快速开始的第一项）。</summary>
    private void OnPrimaryCta(object? sender, RoutedEventArgs e) => Launch(v => v.Kind == ProtocolKind.Iec60870_104);

    /// <summary>Hero 次按钮：打开 Modbus TCP 主站。</summary>
    private void OnSecondaryCta(object? sender, RoutedEventArgs e) =>
        Launch(v => v.Kind == ProtocolKind.ModbusTcp && v.Role == StationRole.Master);

    /// <summary>协议卡 / 快速开始里的入口：从按钮的 DataContext 取具体变体。</summary>
    private void OnLaunchItem(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: HomeLaunchItem item } && DataContext is HomeViewModel vm)
            vm.OpenPageCommand.Execute(item.Variant);
    }

    private void Launch(Func<ProtocolVariant, bool> match)
    {
        if (DataContext is not HomeViewModel vm) return;
        var target = vm.QuickStarts.FirstOrDefault(q => match(q.Variant));
        if (target is not null) vm.OpenPageCommand.Execute(target.Variant);
    }
}
