namespace ThingsSimulator.Protocols.Modbus;

/// <summary>Modbus FC 43 (0x2B / MEI 0x0E) 读设备标识的公共常量与对象名。</summary>
public static class ModbusDeviceId
{
    public const byte Function = 0x2B;
    public const byte MeiType = 0x0E;

    public static string ObjectName(byte id) => id switch
    {
        0x00 => "厂商名称",
        0x01 => "产品代码",
        0x02 => "版本",
        0x03 => "厂商链接",
        0x04 => "产品名称",
        0x05 => "型号",
        0x06 => "应用名称",
        _ => $"对象 0x{id:X2}"
    };
}
