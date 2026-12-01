using Avalonia.Controls;

namespace ThingsSimulator.UI.Views;

public partial class Iec102MasterView : UserControl
{
    public Iec102MasterView() => InitializeComponent();

    private void PointsGrid_DoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is ViewModels.Iec102MasterViewModel vm && sender is DataGrid grid)
            vm.PickCommand.Execute(grid.SelectedItem as Core.Models.PointItem);
    }
}
