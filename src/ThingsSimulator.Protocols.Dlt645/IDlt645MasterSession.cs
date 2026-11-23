using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Dlt645;

/// <summary>645 主站可下发的命令集。</summary>
public interface IDlt645MasterSession : IProtocolSession
{
    Task ReadDataAsync(int ioa);
    Task ReadFollowUpAsync(int ioa);
    Task ReadAddressAsync();
    Task WriteDataAsync(int ioa, string value);
    Task WriteAddressAsync(string address);
    Task BroadcastTimeAsync();
    Task FreezeAsync(int ioa);
    Task ReadAllAsync();
}
