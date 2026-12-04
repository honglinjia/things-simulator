using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Protocols.Modbus;
using ThingsSimulator.Protocols.RawSerial;
using ThingsSimulator.Protocols.Dlt;
using ThingsSimulator.UI.ViewModels;

namespace ThingsSimulator.App;

internal class Program
{
    public static IServiceProvider Services { get; private set; } = null!;

    [STAThread]
    public static void Main(string[] args)
    {
        Services = ConfigureServices();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect();

    private static IServiceProvider ConfigureServices()
    {
        // 协议插件注册点：新增协议时，在这里追加一行注册。
        // 先填目录再做后续构造，保证菜单与主页在任何时机读取都有数据。
        IProtocolPlugin[] plugins =
        {
            new Iec104Plugin(),
            new Iec101Plugin(),
            new Iec102Plugin(),
            new Iec103Plugin(),
            new Dlt719Plugin(),
            new Dlt667Plugin(),
            new Dlt698Plugin(),
            new ModbusPlugin(),
            new RawSerialPlugin(),
            new Dlt645Plugin()
        };
        ProtocolCatalog.Register(plugins);

        var services = new ServiceCollection();
        foreach (var plugin in plugins)
            services.AddSingleton(plugin);

        // 页面注册点：每个 (协议, 角色) 对应一套独立界面。
        ViewModelFactory.Register(ProtocolKind.Iec60870_104, StationRole.Master, s => new Iec104MasterViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Iec60870_104, StationRole.Slave, s => new Iec104SlaveViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Iec60870_101, StationRole.Master, s => new Iec101MasterViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Iec60870_101, StationRole.Slave, s => new Iec101SlaveViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Iec60870_102, StationRole.Master, s => new Iec102MasterViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Iec60870_102, StationRole.Slave, s => new Iec102SlaveViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Iec60870_103, StationRole.Master, s => new Iec103MasterViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Iec60870_103, StationRole.Slave, s => new Iec103SlaveViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Dlt719, StationRole.Master, s => new Dlt719MasterViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Dlt719, StationRole.Slave, s => new Dlt719SlaveViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Dlt667, StationRole.Master, s => new Dlt667MasterViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Dlt667, StationRole.Slave, s => new Dlt667SlaveViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Dlt698_45, StationRole.Master, s => new Dlt698MasterViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Dlt698_45, StationRole.Slave, s => new Dlt698SlaveViewModel(s));
        // Modbus TCP/RTU 共用主/从界面（命令与点位模型一致，仅链路不同）
        ViewModelFactory.Register(ProtocolKind.ModbusTcp, StationRole.Master, s => new ModbusMasterViewModel(s));
        ViewModelFactory.Register(ProtocolKind.ModbusRtu, StationRole.Master, s => new ModbusMasterViewModel(s));
        ViewModelFactory.Register(ProtocolKind.ModbusTcp, StationRole.Slave, s => new ModbusSlaveViewModel(s));
        ViewModelFactory.Register(ProtocolKind.ModbusRtu, StationRole.Slave, s => new ModbusSlaveViewModel(s));
        ViewModelFactory.Register(ProtocolKind.RawSerial, StationRole.Master, s => new RawSerialMasterViewModel(s));
        ViewModelFactory.Register(ProtocolKind.RawSerial, StationRole.Slave, s => new RawSerialSlaveViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Dlt645_2007, StationRole.Master, s => new Dlt645MasterViewModel(s));
        ViewModelFactory.Register(ProtocolKind.Dlt645_2007, StationRole.Slave, s => new Dlt645SlaveViewModel(s));

        services.AddSingleton<MainWindowViewModel>();

        return services.BuildServiceProvider();
    }
}
