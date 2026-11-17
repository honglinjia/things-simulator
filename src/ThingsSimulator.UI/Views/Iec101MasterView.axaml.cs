using Avalonia.Controls;
using Avalonia.Interactivity;
using ThingsSimulator.UI.ViewModels;

namespace ThingsSimulator.UI.Views;

public partial class Iec101MasterView : UserControl
{
    public Iec101MasterView() => InitializeComponent();

    private void PointsGrid_DoubleTapped(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MasterViewModelBase vm && vm.SelectedPoint is not null)
            vm.PickCommand.Execute(vm.SelectedPoint);
    }
}
