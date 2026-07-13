namespace MksCanControl;

public static class Rs485ServoProtocol
{
    public const byte RequestHead = 0xFA;
    public const byte ResponseHead = 0xFB;

    public static byte[] BuildPacket(byte slaveAddress, byte commandCode, params byte[] body)
    {
        var packet = new byte[body.Length + 4];
        packet[0] = RequestHead;
        packet[1] = slaveAddress;
        packet[2] = commandCode;
        Array.Copy(body, 0, packet, 3, body.Length);
        packet[^1] = ComputeChecksum(packet.AsSpan(0, packet.Length - 1));
        return packet;
    }

    public static byte ComputeChecksum(ReadOnlySpan<byte> packetWithoutChecksum)
    {
        var sum = 0;
        foreach (var value in packetWithoutChecksum)
        {
            sum += value;
        }

        return unchecked((byte)(sum & 0xFF));
    }

    public static bool HasValidChecksum(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 4)
        {
            return false;
        }

        return ComputeChecksum(packet[..^1]) == packet[^1];
    }

    public static byte[] EncodeUInt32(int value)
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Unsigned 32-bit value must be non-negative.");
        }

        return
        [
            (byte)((value >> 24) & 0xFF),
            (byte)((value >> 16) & 0xFF),
            (byte)((value >> 8) & 0xFF),
            (byte)(value & 0xFF)
        ];
    }

    public static byte[] EncodeInt32(int value) =>
    [
        (byte)((value >> 24) & 0xFF),
        (byte)((value >> 16) & 0xFF),
        (byte)((value >> 8) & 0xFF),
        (byte)(value & 0xFF)
    ];

    public static int ReadInt32BigEndian(ReadOnlySpan<byte> bytes) => MksServoProtocol.ReadInt32BigEndian(bytes);

    public static long ReadInt48BigEndian(ReadOnlySpan<byte> bytes) => MksServoProtocol.ReadInt48BigEndian(bytes);

    public static ushort ReadUInt16BigEndian(ReadOnlySpan<byte> bytes) => (ushort)MksServoProtocol.ReadUInt16BigEndian(bytes);

    public static short ReadInt16BigEndian(ReadOnlySpan<byte> bytes) => MksServoProtocol.ReadInt16BigEndian(bytes);

    public static int GetResponseLength(byte commandCode) =>
        commandCode switch
        {
            0x30 => 10,
            0x31 => 10,
            0x32 => 6,
            0x33 => 8,
            0x34 => 5,
            0x35 => 10,
            0x39 => 8,
            0x47 => 38,
            0x48 => 31,
            _ => 5
        };

    public static string DescribeBaudCode(byte code) =>
        code switch
        {
            0x01 => "9600",
            0x02 => "19200",
            0x03 => "25000",
            0x04 => "38400",
            0x05 => "57600",
            0x06 => "115200",
            0x07 => "256000",
            _ => $"Unknown ({code})"
        };
}
