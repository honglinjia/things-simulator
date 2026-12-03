using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.UI.Services;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>报文输入格式：HEX 字节串或普通文本。</summary>
public sealed record InputFormatOption(string Label, bool IsHex);

/// <summary>FT1.2 链路地址字节数选项。</summary>
public sealed record LinkAddressOption(string Label, int Value);

/// <summary>
/// 左侧菜单「报文解析器」打开的独立标签页：不创建通信会话，
/// 粘贴一帧报文即可逐层查看字段解释，适合初学与联调对照。
/// </summary>
public partial class ParserViewModel : WorkspaceTabViewModel
{
    private ParserOption? _selectedProtocol;
    private InputFormatOption? _selectedInputFormat;
    private string _input = string.Empty;
    private string _hintText = string.Empty;
    private int _linkAddressLength = 1;
    private LinkAddressOption? _selectedLinkAddress;
    private string _resultSummary = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _hasResult;
    private bool _hasError;
    private ParserDiagram? _diagram;
    private ParserSequenceDiagram? _sequenceDiagram;

    public ParserViewModel(string protocolKey) : base("报文解析器", "FRAME PARSER")
    {
        Protocols = new ObservableCollection<ParserOption>(ProtocolFrameParser.Options);
        InputFormats = new ObservableCollection<InputFormatOption>
        {
            new("HEX", true),
            new("文本", false)
        };
        LinkAddressOptions = new ObservableCollection<LinkAddressOption>
        {
            new("0 字节", 0),
            new("1 字节", 1),
            new("2 字节", 2)
        };
        SelectedLinkAddress = LinkAddressOptions[1];

        SelectedProtocol = ProtocolFrameParser.Find(protocolKey) ?? Protocols[0];
    }

    /// <summary>当前选中的协议键；页面内切换协议时同步更新。</summary>
    public string ProtocolKey => SelectedProtocol?.Key ?? string.Empty;

    /// <summary>页面内切换协议：复用选项变更逻辑，载入对应示例与格式。</summary>
    public void SwitchProtocol(string key)
    {
        var option = ProtocolFrameParser.Find(key);
        if (option is not null) SelectedProtocol = option;
    }

    public override bool IsSession => false;
    public override string TabAccent => "#F59E0B";
    public override string TabAccentTint => "#3A2F16";

    public ObservableCollection<ParserOption> Protocols { get; }
    public ObservableCollection<InputFormatOption> InputFormats { get; }
    public ObservableCollection<LinkAddressOption> LinkAddressOptions { get; }
    public ObservableCollection<ParserField> Fields { get; } = new();

    public string HeaderText => SelectedProtocol?.Label ?? "报文解析器";

    public ParserOption? SelectedProtocol
    {
        get => _selectedProtocol;
        set
        {
            if (!SetProperty(ref _selectedProtocol, value)) return;
            OnPropertyChanged(nameof(HeaderText));
            OnPropertyChanged(nameof(ProtocolKey));
            OnPropertyChanged(nameof(ShowLinkAddress));
            if (value is null) return;

            HintText = value.Hint;
            SelectedInputFormat = InputFormats.First(f => f.IsHex == value.DefaultHex);
            Input = value.Sample;
            ClearResult();
            SetStatus($"已载入 {value.Family} 示例报文");
        }
    }

    public InputFormatOption? SelectedInputFormat
    {
        get => _selectedInputFormat;
        set => SetProperty(ref _selectedInputFormat, value);
    }

    public string Input
    {
        get => _input;
        set => SetProperty(ref _input, value);
    }

    public string HintText
    {
        get => _hintText;
        set => SetProperty(ref _hintText, value);
    }

    /// <summary>FT1.2 协议的链路地址字节数下拉项，与 LinkAddressLength 同步。</summary>
    public LinkAddressOption? SelectedLinkAddress
    {
        get => _selectedLinkAddress;
        set
        {
            if (!SetProperty(ref _selectedLinkAddress, value)) return;
            if (value is not null) LinkAddressLength = value.Value;
        }
    }

    /// <summary>FT1.2 协议的链路地址字节数；其他协议忽略。</summary>
    public int LinkAddressLength
    {
        get => _linkAddressLength;
        set => SetProperty(ref _linkAddressLength, Math.Clamp(value, 0, 2));
    }

    public bool ShowLinkAddress =>
        SelectedProtocol?.Key is "iec101" or "iec102" or "iec103" or "dlt667" or "dlt719";

    public string ResultSummary
    {
        get => _resultSummary;
        set => SetProperty(ref _resultSummary, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    public bool HasResult
    {
        get => _hasResult;
        set => SetProperty(ref _hasResult, value);
    }

    public bool HasError
    {
        get => _hasError;
        set => SetProperty(ref _hasError, value);
    }

    public bool HasFields => Fields.Count > 0;

    /// <summary>上（帧头）/ 中（ASDU）/ 下（明细表）三层结构图的数据。</summary>
    public ParserDiagram? Diagram
    {
        get => _diagram;
        private set => SetProperty(ref _diagram, value);
    }

    public bool HasDiagram => Diagram is not null && !Diagram.IsEmpty;

    /// <summary>当前协议的主从时序图；切换协议即刷新，解析后高亮当前帧。</summary>
    public ParserSequenceDiagram? SequenceDiagram
    {
        get => _sequenceDiagram;
        private set => SetProperty(ref _sequenceDiagram, value);
    }

    public bool HasSequenceDiagram => SequenceDiagram is not null && !SequenceDiagram.IsEmpty;

    [RelayCommand]
    private void Parse()
    {
        if (SelectedProtocol is null) return;

        var result = ProtocolFrameParser.Parse(
            SelectedProtocol,
            Input,
            SelectedInputFormat?.IsHex ?? SelectedProtocol.DefaultHex,
            LinkAddressLength);

        Fields.Clear();
        foreach (var field in result.Fields) Fields.Add(field);
        OnPropertyChanged(nameof(HasFields));

        Diagram = result.Diagram;
        OnPropertyChanged(nameof(HasDiagram));

        SequenceDiagram = result.SequenceDiagram;
        OnPropertyChanged(nameof(HasSequenceDiagram));

        ResultSummary = result.Summary;
        ErrorMessage = result.Error;
        HasResult = true;
        HasError = !result.Ok && !string.IsNullOrWhiteSpace(result.Error);
        SetStatus(result.Ok ? $"解析完成 · {result.Fields.Count} 个字段" : "解析失败");
    }

    [RelayCommand]
    private void LoadSample()
    {
        if (SelectedProtocol is null) return;
        Input = SelectedProtocol.Sample;
        SelectedInputFormat = InputFormats.First(f => f.IsHex == SelectedProtocol.DefaultHex);
        ClearResult();
        SetStatus($"已载入 {SelectedProtocol.Family} 示例报文");
    }

    [RelayCommand]
    private void Clear()
    {
        Input = string.Empty;
        ClearResult();
        SetStatus("已清空输入与解析结果");
    }

    private void ClearResult()
    {
        Fields.Clear();
        OnPropertyChanged(nameof(HasFields));
        Diagram = null;
        OnPropertyChanged(nameof(HasDiagram));
        SequenceDiagram = ParserSequenceDiagram.Build(ProtocolKey, []);
        OnPropertyChanged(nameof(HasSequenceDiagram));
        ResultSummary = string.Empty;
        ErrorMessage = string.Empty;
        HasResult = false;
        HasError = false;
    }
}
