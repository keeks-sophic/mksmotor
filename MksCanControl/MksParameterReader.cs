namespace MksCanControl;

public static class MksParameterReader
{
    public static async Task<DecodedStatusSnapshot> ReadStatusAsync(MksServoClient client, CancellationToken cancellationToken)
    {
        var encoder = await client.ReadEncoderCarryValueAsync(cancellationToken);
        var axis = await client.ReadAxisAsync(cancellationToken);
        var rawAxis = await client.ReadRawAxisAsync(cancellationToken);
        var speed = await client.ReadSpeedAsync(cancellationToken);
        var io = await client.ReadIoStatusAsync(cancellationToken);
        var en = await client.ReadEnStatusAsync(cancellationToken);
        var protection = await client.ReadProtectionStatusAsync(cancellationToken);
        return new DecodedStatusSnapshot(encoder, axis, rawAxis, speed, io, en, protection);
    }

    public static async Task<ReadableParameterSnapshot> ReadFriendlyParametersAsync(MksServoClient client, CancellationToken cancellationToken)
    {
        var rows = new List<DecodedValue>();

        await AddModeAsync(client, rows, cancellationToken);
        await AddCurrentAsync(client, rows, cancellationToken);
        await AddCanResponseAsync(client, rows, cancellationToken);
        await AddHomeSettingsAsync(client, rows, cancellationToken);
        await AddNoLimitHomeAsync(client, rows, cancellationToken);
        await AddZeroModeAsync(client, rows, cancellationToken);
        await AddProtectionConfigAsync(client, rows, cancellationToken);

        return new ReadableParameterSnapshot(rows);
    }

    private static async Task AddModeAsync(MksServoClient client, List<DecodedValue> rows, CancellationToken cancellationToken)
    {
        var payload = await client.ReadSystemParameterAsync(MksServoProtocol.SetModeCode, cancellationToken);
        if (!TryGetParamBytes(payload, MksServoProtocol.SetModeCode, 1, out var param))
        {
            return;
        }

        rows.Add(new("Work Mode", DecodeWorkMode(param[0])));
    }

    private static async Task AddCurrentAsync(MksServoClient client, List<DecodedValue> rows, CancellationToken cancellationToken)
    {
        var payload = await client.ReadSystemParameterAsync(MksServoProtocol.SetCurrentCode, cancellationToken);
        if (!TryGetParamBytes(payload, MksServoProtocol.SetCurrentCode, 2, out var param))
        {
            return;
        }

        var current = MksServoProtocol.ReadUInt16BigEndian(param);
        rows.Add(new("Work Current", $"{current} mA"));
    }

    private static async Task AddCanResponseAsync(MksServoClient client, List<DecodedValue> rows, CancellationToken cancellationToken)
    {
        var payload = await client.ReadSystemParameterAsync(MksServoProtocol.SetResponseCode, cancellationToken);
        if (!TryGetParamBytes(payload, MksServoProtocol.SetResponseCode, 2, out var param))
        {
            return;
        }

        rows.Add(new("CAN Respond", param[0] == 0 ? "Disabled" : "Enabled"));
        rows.Add(new("CAN Active Notify", param[1] == 0 ? "Disabled" : "Enabled"));
    }

    private static async Task AddHomeSettingsAsync(MksServoClient client, List<DecodedValue> rows, CancellationToken cancellationToken)
    {
        var payload = await client.ReadSystemParameterAsync(MksServoProtocol.SetHomeParametersCode, cancellationToken);
        if (!TryGetParamBytes(payload, MksServoProtocol.SetHomeParametersCode, 6, out var param))
        {
            return;
        }

        rows.Add(new("Home Trigger", param[0] == 0 ? "Low" : "High"));
        rows.Add(new("Home Direction", param[1] == 0 ? "CW" : "CCW"));
        rows.Add(new("Home Speed", $"{MksServoProtocol.ReadUInt16BigEndian(param.AsSpan(2, 2))} RPM"));
        rows.Add(new("End Limit", param[4] == 0 ? "Disabled" : "Enabled"));
        rows.Add(new("Home Mode", param[5] == 0 ? "Limit switch" : "No limit"));
    }

    private static async Task AddNoLimitHomeAsync(MksServoClient client, List<DecodedValue> rows, CancellationToken cancellationToken)
    {
        var payload = await client.ReadSystemParameterAsync(MksServoProtocol.SetNoLimitHomeCode, cancellationToken);
        if (!TryGetParamBytes(payload, MksServoProtocol.SetNoLimitHomeCode, 6, out var param))
        {
            return;
        }

        var returnValue =
            ((uint)param[0] << 24) |
            ((uint)param[1] << 16) |
            ((uint)param[2] << 8) |
            param[3];
        var current = MksServoProtocol.ReadUInt16BigEndian(param.AsSpan(4, 2));
        rows.Add(new("NoLimit Return Axis", $"0x{returnValue:X8}"));
        rows.Add(new("NoLimit Home Current", $"{current} mA"));
    }

    private static async Task AddZeroModeAsync(MksServoClient client, List<DecodedValue> rows, CancellationToken cancellationToken)
    {
        var payload = await client.ReadSystemParameterAsync(MksServoProtocol.SetZeroModeCode, cancellationToken);
        if (!TryGetParamBytes(payload, MksServoProtocol.SetZeroModeCode, 4, out var param))
        {
            return;
        }

        rows.Add(new("Power On Zero Mode", param[0] switch
        {
            0 => "Disabled",
            1 => "DirMode",
            2 => "NearMode",
            _ => $"Unknown ({param[0]})"
        }));
        rows.Add(new("Set Zero Action", param[1] switch
        {
            0 => "Clear zero",
            1 => "Set zero",
            2 => "Keep zero",
            _ => $"Unknown ({param[1]})"
        }));
        rows.Add(new("Zero Speed Level", param[2].ToString()));
        rows.Add(new("Zero Direction", param[3] == 0 ? "CW" : "CCW"));
    }

    private static async Task AddProtectionConfigAsync(MksServoClient client, List<DecodedValue> rows, CancellationToken cancellationToken)
    {
        var payload = await client.ReadSystemParameterAsync(MksServoProtocol.SetProtectionConfigCode, cancellationToken);
        if (!TryGetParamBytes(payload, MksServoProtocol.SetProtectionConfigCode, 5, out var param))
        {
            return;
        }

        var control = param[0];
        rows.Add(new("En Trigger Zero", (control & 0x02) == 0 ? "Disabled" : "Enabled"));
        rows.Add(new("Position Error Protect", (control & 0x01) == 0 ? "Disabled" : "Enabled"));
        rows.Add(new("Protection Time", $"{MksServoProtocol.ReadUInt16BigEndian(param.AsSpan(1, 2))} ticks"));
        rows.Add(new("Protection Error Threshold", MksServoProtocol.ReadUInt16BigEndian(param.AsSpan(3, 2)).ToString()));
    }

    private static bool TryGetParamBytes(byte[]? payload, byte expectedCode, int paramLength, out byte[] param)
    {
        param = [];
        if (payload is null || payload.Length < 2)
        {
            return false;
        }

        if (payload[0] != expectedCode)
        {
            return false;
        }

        if (payload.Length == 4 && payload[1] == 0xFF && payload[2] == 0xFF)
        {
            return false;
        }

        var expectedLength = 1 + paramLength + 1;
        if (payload.Length != expectedLength)
        {
            return false;
        }

        param = payload.Skip(1).Take(paramLength).ToArray();
        return true;
    }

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
}
