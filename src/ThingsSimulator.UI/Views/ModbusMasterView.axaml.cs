using Avalonia.Controls;

namespace ThingsSimulator.UI.Views;

public partial class ModbusMasterView : UserControl
{
    public ModbusMasterView() => InitializeComponent();

    private void PointsGrid_DoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is ViewModels.ModbusMasterViewModel vm && sender is DataGrid grid)
            vm.PickCommand.Execute(grid.SelectedItem as Core.Models.PointItem);
    }
}
