using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ThingsSimulator.UI.Services;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>
/// 左侧「工具 → 时序图」打开的独立标签页：按协议展示主站/从站分阶段问答，
/// 不解析报文、不创建通信会话，只做协议时序教学与联调对照。
/// </summary>
public partial class SequenceViewModel : WorkspaceTabViewModel
{
    private ParserOption? _selectedProtocol;
    private ParserSequenceDiagram _diagram = new();

    public SequenceViewModel(string protocolKey = "iec104") : base("协议时序图", "SEQUENCE DIAGRAM")
    {
        Protocols = new ObservableCollection<ParserOption>(ProtocolFrameParser.Options);
        SelectedProtocol = ProtocolFrameParser.Find(protocolKey)
            ?? ProtocolFrameParser.Find("iec104")
            ?? Protocols[0];
    }

    public override bool IsSession => false;
    public override string TabAccent => "#22D3EE";
    public override string TabAccentTint => "#0C2E3A";

    public ObservableCollection<ParserOption> Protocols { get; }

    public string HeaderText => SelectedProtocol?.Key switch
    {
        "iec101" => "101 时序图",
        "iec102" => "102 时序图",
        "iec103" => "103 时序图",
        "iec104" => "104 时序图",
        "dlt645" => "645 时序图",
        "dlt667" => "667 时序图",
        "dlt719" => "719 时序图",
        "modbustcp" => "Modbus TCP 时序图",
        "modbusrtu" => "Modbus RTU 时序图",
        "rawserial" => "裸串口时序图",
        _ => "协议时序图"
    };

    public ParserOption? SelectedProtocol
    {
        get => _selectedProtocol;
        set
        {
            if (!SetProperty(ref _selectedProtocol, value)) return;
            OnPropertyChanged(nameof(HeaderText));
            if (value is null) return;
            Diagram = ParserSequenceDiagram.Build(value.Key, [], string.Empty);
            SetStatus($"已载入 {value.Family} 协议时序");
        }
    }

    /// <summary>分阶段的主从时序；切换协议即时刷新。</summary>
    public ParserSequenceDiagram Diagram
    {
        get => _diagram;
        private set => SetProperty(ref _diagram, value);
    }

    public bool HasDiagram => !Diagram.IsEmpty;

    /// <summary>供菜单/测试复用：直接切到指定协议键。</summary>
    public void SwitchProtocol(string key)
    {
        var option = ProtocolFrameParser.Find(key);
        if (option is not null) SelectedProtocol = option;
    }
}
