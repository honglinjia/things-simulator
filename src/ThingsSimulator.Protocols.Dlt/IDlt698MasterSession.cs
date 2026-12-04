using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>698 主站可下发的命令集。</summary>
public interface IDlt698MasterSession : IProtocolSession
{
    Task ReadAllAsync();
    Task ReadObjectAsync(int oi);
    Task WriteObjectAsync(int oi, string value);
    Task SyncTimeAsync();
}
