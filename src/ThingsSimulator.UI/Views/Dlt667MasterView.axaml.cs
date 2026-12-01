using Avalonia.Controls;

namespace ThingsSimulator.UI.Views;

public partial class Dlt667MasterView : UserControl
{
    public Dlt667MasterView() => InitializeComponent();

    private void PointsGrid_DoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is ViewModels.Dlt667MasterViewModel vm && sender is DataGrid grid)
            vm.PickCommand.Execute(grid.SelectedItem as Core.Models.PointItem);
    }
}
