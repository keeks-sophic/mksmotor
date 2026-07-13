namespace MksCanControl;

public static class Rs485ParameterReader
{
    public static async Task<IReadOnlyList<DecodedValue>> ReadStatusAsync(Rs485ServoClient client, CancellationToken cancellationToken)
    {
        var packet = await client.ReadAllStatusAsync(cancellationToken);

        var axis = Rs485ServoProtocol.ReadInt48BigEndian(packet.AsSpan(4, 6));
        var rawAxis = Rs485ServoProtocol.ReadInt48BigEndian(packet.AsSpan(17, 6));
        var speed = Rs485ServoProtocol.ReadInt16BigEndian(packet.AsSpan(10, 2));
        var pulses = Rs485ServoProtocol.ReadInt32BigEndian(packet.AsSpan(12, 4));
        var io = packet[16];
        var error = Rs485ServoProtocol.ReadInt32BigEndian(packet.AsSpan(23, 4));
        var en = packet[27];
        var zeroStatus = packet[28];
        var protection = packet[29];

        var encoder = DecodeEncoder(axis);
        var snapshot = new DecodedStatusSnapshot(encoder, axis, rawAxis, speed, io, en, protection);
        var rows = snapshot.ToRows().ToList();
        rows.Insert(0, new DecodedValue("Motor Status", DecodeMotorStatus(packet[3])));
        rows.Add(new DecodedValue("Pulses", pulses.ToString()));
        rows.Add(new DecodedValue("Axis Error", error.ToString()));
        rows.Add(new DecodedValue("Power-On Zero", DecodeZeroStatus(zeroStatus)));
        return rows;
    }

    public static async Task<IReadOnlyList<DecodedValue>> ReadFriendlyParametersAsync(Rs485ServoClient client, CancellationToken cancellationToken)
    {
        var packet = await client.ReadAllConfigurationAsync(cancellationToken);

        var rows = new List<DecodedValue>
        {
            new("Work Mode", DecodeWorkMode(packet[3])),
            new("Work Current", $"{Rs485ServoProtocol.ReadUInt16BigEndian(packet.AsSpan(4, 2))} mA"),
            new("Hold Current", DecodeHoldCurrent(packet[6])),
            new("Subdivision", packet[7].ToString()),
            new("En Mode", DecodeEnMode(packet[8])),
            new("Direction", packet[9] == 0 ? "CW" : "CCW"),
            new("Auto Screen Off", packet[10] == 0 ? "Disabled" : "Enabled"),
            new("Stall Protect", packet[11] == 0 ? "Disabled" : "Enabled"),
            new("Interpolation", packet[12] == 0 ? "Disabled" : "Enabled"),
            new("UART Baud", Rs485ServoProtocol.DescribeBaudCode(packet[13])),
            new("Slave Address", packet[14].ToString()),
            new("Group Address", $"0x{packet[15]:X2}"),
            new("Respond", packet[16] == 0 ? "Disabled" : "Enabled"),
            new("Active Notify", packet[17] == 0 ? "Disabled" : "Enabled"),
            new("Modbus RTU", packet[18] == 0 ? "Disabled" : "Enabled"),
            new("Key Lock", packet[19] == 0 ? "Unlocked" : "Locked"),
            new("Home Trigger", packet[20] == 0 ? "Low" : "High"),
            new("Home Direction", packet[21] == 0 ? "CW" : "CCW"),
            new("Home Speed", $"{Rs485ServoProtocol.ReadUInt16BigEndian(packet.AsSpan(22, 2))} RPM"),
            new("End Limit", packet[24] == 0 ? "Disabled" : "Enabled"),
            new("NoLimit Return Axis", $"0x{(uint)Rs485ServoProtocol.ReadInt32BigEndian(packet.AsSpan(25, 4)):X8}"),
            new("NoLimit Home Mode", packet[29] == 0 ? "Limit switch" : "No limit"),
            new("NoLimit Home Current", $"{Rs485ServoProtocol.ReadUInt16BigEndian(packet.AsSpan(30, 2))} mA"),
            new("Limit Remap", packet[32] == 0 ? "Disabled" : "Enabled"),
            new("Power-On Zero Mode", DecodeZeroMode(packet[33])),
            new("Zero Speed Level", packet[35].ToString()),
            new("Zero Direction", packet[36] == 0 ? "CW" : "CCW")
        };

        return rows;
    }

    private static EncoderCarryValue DecodeEncoder(long axis)
    {
        const int perTurn = 0x4000;

        var carry = (int)Math.Floor(axis / (double)perTurn);
        var value = (int)(axis - ((long)carry * perTurn));
        if (value < 0)
        {
            carry -= 1;
            value += perTurn;
        }

        return new EncoderCarryValue(carry, value);
    }

    private static string DecodeMotorStatus(byte status) =>
        status switch
        {
            0 => "Motor running",
            1 => "Motor stopped",
            _ => $"Unknown ({status})"
        };

    private static string DecodeZeroStatus(byte status) =>
        status switch
        {
            0 => "Going to zero",
            1 => "Zero success",
            2 => "Zero failed",
            _ => $"Unknown ({status})"
        };

    private static string DecodeWorkMode(byte value) =>
        value switch
        {
            0 => "CR_OPEN",
            1 => "CR_CLOSE",
            2 => "CR_VFOC",
            3 => "SR_OPEN",
            4 => "SR_CLOSE",
            5 => "SR_VFOC",
            _ => $"Unknown ({value})"
        };

    private static string DecodeHoldCurrent(byte value) =>
        value <= 8 ? $"{(value + 1) * 10}%" : $"Unknown ({value})";

    private static string DecodeEnMode(byte value) =>
        value switch
        {
            0 => "Active low",
            1 => "Active high",
            2 => "Always enabled",
            _ => $"Unknown ({value})"
        };

    private static string DecodeZeroMode(byte value) =>
        value switch
        {
            0 => "Disabled",
            1 => "DirMode",
            2 => "NearMode",
            _ => $"Unknown ({value})"
        };
}
