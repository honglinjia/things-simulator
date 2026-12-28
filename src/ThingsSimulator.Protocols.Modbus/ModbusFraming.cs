using System.Buffers.Binary;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>Modbus 四个数据区。</summary>
public enum MbArea
{
    Coil,
    DiscreteInput,
    HoldingRegister,
    InputRegister
}

/// <summary>
/// Modbus 链路层组帧/拆帧：MBAP（TCP）与 RTU（CRC16）。
/// 只负责“字节边界 + 校验”，功能码语义全部交给 NModbus。
/// </summary>
internal static class ModbusFraming
{
    public static string Hex(byte[]? bytes) =>
        bytes is null || bytes.Length == 0 ? string.Empty : BitConverter.ToString(bytes).Replace('-', ' ');

    // ---------------------------------------------------------------- MBAP

    /// <summary>MBAP 帧总长：6 字节头 + 长度域（含单元标识）。</summary>
    public static int MbapLength(ReadOnlySpan<byte> buffer) => 6 + (buffer[4] << 8 | buffer[5]);

    public static bool IsMbapComplete(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 6) return false;
        int lengthField = buffer[4] << 8 | buffer[5];
        // 长度域 = 单元标识(1) + PDU(1~253)，合法范围 2~254
        if (lengthField is < 2 or > 254) return false;
        return buffer.Length >= 6 + lengthField;
    }

    public static (ushort TransactionId, byte UnitId, byte[] Pdu) ParseMbap(ReadOnlySpan<byte> frame)
    {
        var tid = BinaryPrimitives.ReadUInt16BigEndian(frame);
        var unit = frame[6];
        var pdu = frame[7..].ToArray();
        return (tid, unit, pdu);
    }

    public static byte[] WrapMbap(ushort transactionId, byte unitId, ReadOnlySpan<byte> pdu)
    {
        var frame = new byte[7 + pdu.Length];
        BinaryPrimitives.WriteUInt16BigEndian(frame, transactionId);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(4), (ushort)(pdu.Length + 1));
        frame[6] = unitId;
        pdu.CopyTo(frame.AsSpan(7));
        return frame;
    }

    // ---------------------------------------------------------------- RTU

    public static byte[] WrapRtu(byte unitId, ReadOnlySpan<byte> pdu)
    {
        var frame = new byte[1 + pdu.Length + 2];
        frame[0] = unitId;
        pdu.CopyTo(frame.AsSpan(1));
        var crc = Crc16(frame.AsSpan(0, frame.Length - 2));
        frame[^2] = (byte)(crc & 0xFF);
        frame[^1] = (byte)(crc >> 8);
        return frame;
    }

    public static bool TryParseRtu(ReadOnlySpan<byte> frame, out byte unitId, out byte[] pdu)
    {
        unitId = 0;
        pdu = Array.Empty<byte>();
        if (frame.Length < 4) return false;
        var crc = Crc16(frame[..^2]);
        if (frame[^2] != (byte)(crc & 0xFF) || frame[^1] != (byte)(crc >> 8)) return false;
        unitId = frame[0];
        pdu = frame[1..^2].ToArray();
        return true;
    }

    /// <summary>标准 Modbus CRC16（多项式 0xA001，初值 0xFFFF）。</summary>
    public static ushort Crc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ 0xA001) : (ushort)(crc >> 1);
        }
        return crc;
    }

    // ---------------------------------------------------------------- 异常应答

    public static byte[] ExceptionPdu(byte function, byte code) => new[] { (byte)(function | 0x80), code };

    public static string ExceptionText(byte code) => code switch
    {
        0x01 => "非法功能码 (01)",
        0x02 => "非法数据地址 (02)",
        0x03 => "非法数据值 (03)",
        0x04 => "从站设备故障 (04)",
        0x05 => "确认，需长时间处理 (05)",
        0x06 => "从站设备忙 (06)",
        _ => $"异常码 0x{code:X2}"
    };

    // ---------------------------------------------------------------- 日志用帧长推算

    /// <summary>TCP 或 RTU 应答帧长（主站视角），用于从流中切出完整帧做报文显示。</summary>
    public static bool TryResponseLength(ReadOnlySpan<byte> buffer, bool tcp, out int length)
    {
        length = 0;
        if (tcp)
        {
            if (buffer.Length < 6) return false;
            length = MbapLength(buffer);
            return length is >= 8 and <= 260 && buffer.Length >= length;
        }

        if (buffer.Length < 2) return false;
        byte fc = buffer[1];
        if ((fc & 0x80) != 0) { length = 5; return buffer.Length >= 5; }
        if (fc is 0x01 or 0x02 or 0x03 or 0x04)
        {
            if (buffer.Length < 3) return false;
            length = 5 + buffer[2];
            return buffer.Length >= length;
        }
        if (fc == ModbusDeviceId.Function)
        {
            // RTU: [站号][0x2B][0x0E][类别][一致性][后续][下一对象][数量][对象...][CRC×2]
            if (buffer.Length < 8) return false;
            int objects = buffer[7];
            int pos = 8;
            for (int i = 0; i < objects; i++)
            {
                if (buffer.Length < pos + 2) return false;
                pos += 2 + buffer[pos + 1];
            }
            length = pos + 2;
            return buffer.Length >= length;
        }
        length = 8;
        return buffer.Length >= 8;
    }
}
