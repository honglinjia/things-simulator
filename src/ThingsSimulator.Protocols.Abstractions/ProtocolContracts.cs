using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Abstractions;

/// <summary>
/// 协议会话的统一契约。UI 只依赖此接口，不感知具体协议实现。
/// 新增协议（Modbus / 串口等）只需实现该接口并注册插件。
/// </summary>
public interface IProtocolSession : IDisposable
{
    string Id { get; }
    SessionConfig Config { get; }
    LinkState State { get; }

    /// <summary>当前点位快照。线程安全，UI 层订阅 PointChanged 后同步到自己的集合。</summary>
    IReadOnlyList<PointItem> Points { get; }

    event EventHandler<LinkState>? StateChanged;
    event EventHandler<PointItem>? PointChanged;
    event EventHandler<int>? PointRemoved;
    event EventHandler? PointsCleared;
    event EventHandler<FrameLog>? FrameLogged;
    event EventHandler<string>? Notification;

    Task StartAsync();
    Task StopAsync();
}

/// <summary>主站会话：能主动下发命令。</summary>
public interface IMasterSession : IProtocolSession
{
    Task SendInterrogationAsync(byte qoi);
    Task SendReadAsync(int ioa);
    Task SendSingleCommandAsync(int ioa, bool on, bool select = false);
    Task SendDoubleCommandAsync(int ioa, int state, bool select = false);
    Task SendSetpointNormalizedAsync(int ioa, float value, bool select = false);
    Task SendSetpointScaledAsync(int ioa, int value, bool select = false);
    Task SendSetpointShortAsync(int ioa, float value, bool select = false);
    Task SendCounterInterrogationAsync();
    Task SendClockSyncAsync();
}

/// <summary>
/// 具备可编辑点表的会话（IEC 60870 / Modbus）。
/// 裸串口会话没有点表，因此不实现此接口；UI 通过类型判断安全跳过。
/// </summary>
public interface IPointTableSession : IProtocolSession
{
    /// <summary>整表替换（保留点位上的仿真参数、品质与时标）。</summary>
    void ReplacePoints(IReadOnlyList<PointItem> points);
}

/// <summary>从站会话：能模拟点位、接收主站命令。</summary>
public interface ISlaveSession : IProtocolSession
{
    event EventHandler<CommandReceived>? CommandReceived;
    void SetPointValue(int ioa, string value);
    void TogglePoint(int ioa);
    void AddPoint(int ioa, string name, string value, PointKind kind);
    void RemovePoint(int ioa);
    void ClearPoints();
}

/// <summary>菜单中的一个可打开项（例如 104-主站）。</summary>
public sealed record ProtocolVariant(
    ProtocolKind Kind,
    StationRole Role,
    string Title,
    string Subtitle);

/// <summary>协议插件描述：一个插件可以承载多个变体（如 104/101 × 主/从）。</summary>
public interface IProtocolPlugin
{
    string Name { get; }
    IReadOnlyList<ProtocolVariant> Variants { get; }

    SessionConfig CreateDefaultConfig(ProtocolVariant variant);
    IProtocolSession CreateSession(SessionConfig config);
}

/// <summary>插件目录：由 App 启动时统一注册，UI 通过它生成左侧菜单。</summary>
public static class ProtocolCatalog
{
    private static readonly List<IProtocolPlugin> Plugins = new();

    public static IReadOnlyList<IProtocolPlugin> All => Plugins;

    public static void Register(params IProtocolPlugin[] plugins)
    {
        foreach (var plugin in plugins)
        {
            if (Plugins.Any(p => p.Name == plugin.Name)) continue;
            Plugins.Add(plugin);
        }
    }

    public static IEnumerable<ProtocolVariant> AllVariants() => Plugins.SelectMany(p => p.Variants);

    public static IProtocolPlugin? Find(ProtocolKind kind) =>
        Plugins.FirstOrDefault(p => p.Variants.Any(v => v.Kind == kind));
}
