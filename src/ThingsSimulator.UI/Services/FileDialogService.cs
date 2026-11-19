using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace ThingsSimulator.UI.Services;

/// <summary>
/// 基于 Avalonia StorageProvider 的文件对话框。主窗口就绪后 Attach，
/// 未就绪时抛出可读错误而不是空引用崩溃。
/// </summary>
public sealed class FileDialogService
{
    private static Window? _owner;

    public static readonly FilePickerFileType ProjectFiles =
        new("工程文件 (*.tsproj)") { Patterns = ["*.tsproj"] };

    public static readonly FilePickerFileType CsvFiles =
        new("点表 CSV (*.csv)") { Patterns = ["*.csv"] };

    public static readonly FilePickerFileType AllFiles =
        new("所有文件") { Patterns = ["*"] };

    public static void Attach(Window window) => _owner = window;

    public static void Detach(Window window)
    {
        if (ReferenceEquals(_owner, window)) _owner = null;
    }

    /// <summary>供工装/无界面场景直接指定窗口（例如 UserControl 的 TopLevel）。</summary>
    public static void AttachTopLevel(TopLevel topLevel)
    {
        if (topLevel is Window window) _owner = window;
    }

    private static IStorageProvider RequireProvider()
    {
        var provider = _owner?.StorageProvider;
        return provider ?? throw new InvalidOperationException("文件对话框不可用：主窗口尚未就绪。");
    }

    public async Task<string?> OpenProjectAsync()
    {
        var files = await RequireProvider().OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "打开工程",
            AllowMultiple = false,
            FileTypeFilter = [ProjectFiles, AllFiles]
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveProjectAsync(string defaultName)
    {
        var file = await RequireProvider().SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "保存工程",
            SuggestedFileName = defaultName,
            DefaultExtension = "tsproj",
            FileTypeChoices = [ProjectFiles, AllFiles]
        });
        return file?.TryGetLocalPath();
    }

    public async Task<string?> OpenCsvAsync()
    {
        var files = await RequireProvider().OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "导入点表 CSV",
            AllowMultiple = false,
            FileTypeFilter = [CsvFiles, AllFiles]
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveCsvAsync(string defaultName)
    {
        var file = await RequireProvider().SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出点表 CSV",
            SuggestedFileName = defaultName,
            DefaultExtension = "csv",
            FileTypeChoices = [CsvFiles, AllFiles]
        });
        return file?.TryGetLocalPath();
    }
}
