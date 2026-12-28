using System;
using System.IO;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ThingsSimulator.UI.ViewModels;

namespace ThingsSimulator.UI.Views;

public partial class ModbusSlaveView : UserControl
{
    private static readonly FilePickerFileType CsvFileType = new("CSV 文件") { Patterns = new[] { "*.csv" } };

    public ModbusSlaveView() => InitializeComponent();

    private async void ImportCsv_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ModbusSlaveViewModel vm) return;
        try
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "导入 Modbus 点表 CSV",
                AllowMultiple = false,
                FileTypeFilter = new[] { CsvFileType }
            });
            if (files.Count == 0) return;

            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            string text = await reader.ReadToEndAsync();
            vm.ImportPointsCsv(text);
        }
        catch (Exception ex)
        {
            vm.ReportCsvMessage($"CSV 导入失败：{ex.Message}");
        }
    }

    private async void ExportCsv_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ModbusSlaveViewModel vm) return;
        try
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "导出 Modbus 点表 CSV",
                SuggestedFileName = $"modbus-points-unit{vm.SelectedUnit}.csv",
                DefaultExtension = "csv",
                FileTypeChoices = new[] { CsvFileType }
            });
            if (file is null) return;

            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            await writer.WriteAsync(vm.ExportPointsCsv());
            await writer.FlushAsync();
            string path = file.TryGetLocalPath() ?? file.Name;
            vm.ReportCsvMessage($"已导出 {vm.Points.Count} 个点位 → {path}");
        }
        catch (Exception ex)
        {
            vm.ReportCsvMessage($"CSV 导出失败：{ex.Message}");
        }
    }
}
