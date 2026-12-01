using Avalonia.Controls;

namespace ThingsSimulator.UI.Views;

public partial class Dlt719MasterView : UserControl
{
    public Dlt719MasterView() => InitializeComponent();

    private void PointsGrid_DoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is ViewModels.Dlt719MasterViewModel vm && sender is DataGrid grid)
            vm.PickCommand.Execute(grid.SelectedItem as Core.Models.PointItem);
    }
}
