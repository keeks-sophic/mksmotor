namespace MksCanControl;

public static class MksServoProtocol
{
    public const byte ReadEncoderCarryCode = 0x30;
    public const byte ReadAxisCode = 0x31;
    public const byte ReadSpeedCode = 0x32;
    public const byte ReadIoStatusCode = 0x34;
    public const byte ReadEnStatusCode = 0x3A;
    public const byte ReleaseProtectionCode = 0x3D;
    public const byte ReadProtectionCode = 0x3E;
    public const byte RestartCode = 0x41;
    public const byte SetModeCode = 0x82;
    public const byte SetCurrentCode = 0x83;
    public const byte SetResponseCode = 0x8C;
    public const byte SetHomeParametersCode = 0x90;
    public const byte GoHomeCode = 0x91;
    public const byte SetAxisZeroCode = 0x92;
    public const byte SetNoLimitHomeCode = 0x94;
    public const byte SetZeroModeCode = 0x9A;
    public const byte SetProtectionConfigCode = 0x9D;
    public const byte EmergencyStopCode = 0xF7;
    public const byte RelativeAxisCode = 0xF4;
    public const byte AbsoluteAxisCode = 0xF5;
    public const byte SpeedModeCode = 0xF6;
    public const byte RelativePulseCode = 0xFD;
    public const byte AbsolutePulseCode = 0xFE;

    public static byte[] BuildPayload(int canId, params byte[] body)
    {
        var payload = new byte[body.Length + 1];
        Array.Copy(body, payload, body.Length);
        payload[^1] = ComputeChecksum(canId, body);
        return payload;
    }

    public static byte ComputeChecksum(int canId, ReadOnlySpan<byte> payloadWithoutChecksum)
    {
        var sum = canId;
        foreach (var value in payloadWithoutChecksum)
        {
            sum += value;
        }

        return unchecked((byte)(sum & 0xFF));
    }

    public static bool HasValidChecksum(CanFrame frame)
    {
        if (frame.Data.Length == 0)
        {
            return false;
        }

        var expected = ComputeChecksum(frame.Id, frame.Data.AsSpan(0, frame.Data.Length - 1));
        return expected == frame.Data[^1];
    }

    public static (byte packedHigh, byte packedLow) PackDirectionAndSpeed(bool clockwise, int speed)
    {
        if (speed is < 0 or > 3000)
        {
            throw new ArgumentOutOfRangeException(nameof(speed), speed, "Speed must be in the range 0..3000 RPM.");
        }

        var directionBit = clockwise ? 0x80 : 0x00;
        var high = (byte)(directionBit | ((speed >> 8) & 0x0F));
        var low = (byte)(speed & 0xFF);
        return (high, low);
    }

    public static byte[] EncodeUInt16(ushort value) =>
        [(byte)(value >> 8), (byte)(value & 0xFF)];

    public static byte[] EncodeUInt24(int value)
    {
        if (value is < 0 or > 0xFFFFFF)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Unsigned 24-bit value is out of range.");
        }

        return
        [
            (byte)((value >> 16) & 0xFF),
            (byte)((value >> 8) & 0xFF),
            (byte)(value & 0xFF)
        ];
    }

    public static byte[] EncodeInt24(int value)
    {
        if (value is < -8388608 or > 8388607)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Signed 24-bit value is out of range.");
        }

        var encoded = value < 0 ? (1 << 24) + value : value;
        return EncodeUInt24(encoded);
    }

    public static short ReadInt16BigEndian(ReadOnlySpan<byte> bytes) =>
        (short)((bytes[0] << 8) | bytes[1]);

    public static int ReadInt32BigEndian(ReadOnlySpan<byte> bytes) =>
        (bytes[0] << 24) |
        (bytes[1] << 16) |
        (bytes[2] << 8) |
        bytes[3];

    public static int ReadUInt16BigEndian(ReadOnlySpan<byte> bytes) =>
        (bytes[0] << 8) | bytes[1];

    public static long ReadInt48BigEndian(ReadOnlySpan<byte> bytes)
    {
        long value =
            ((long)bytes[0] << 40) |
            ((long)bytes[1] << 32) |
            ((long)bytes[2] << 24) |
            ((long)bytes[3] << 16) |
            ((long)bytes[4] << 8) |
            bytes[5];

        if ((bytes[0] & 0x80) != 0)
        {
            value |= unchecked((long)0xFFFF000000000000);
        }

        return value;
    }
}

public enum WorkMode : byte
{
    CrOpen = 0,
    CrClose = 1,
    CrVfoc = 2,
    SrOpen = 3,
    SrClose = 4,
    SrVfoc = 5
}

public sealed record CommandReply(CanFrame Frame)
{
    public byte Code => Frame.Data[0];
    public byte? Status => Frame.Data.Length >= 3 ? Frame.Data[1] : null;
}

public sealed record EncoderCarryValue(int Carry, int Value)
{
    public long Combined => ((long)Carry << 14) + Value;
}

public sealed record HomeSettings(bool TriggerHigh, bool CounterClockwise, ushort SpeedRpm, bool EndLimitEnabled, bool NoLimitMode);
