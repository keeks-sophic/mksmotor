namespace MksCanControl;

public sealed record DecodedValue(string Name, string Value);

public sealed record DecodedStatusSnapshot(
    EncoderCarryValue Encoder,
    long Axis,
    long RawAxis,
    short SpeedRpm,
    byte IoStatus,
    byte EnStatus,
    byte ProtectionStatus)
{
    public IReadOnlyList<DecodedValue> ToRows()
    {
        return
        [
            new("Encoder Carry", Encoder.Carry.ToString()),
            new("Encoder Value", $"0x{Encoder.Value:X4}"),
            new("Combined Encoder", Encoder.Combined.ToString()),
            new("Axis", Axis.ToString()),
            new("Raw Axis", RawAxis.ToString()),
            new("Speed", $"{SpeedRpm} RPM"),
            new("En State", EnStatus == 0 ? "Disabled" : "Enabled"),
            new("Protection", ProtectionStatus == 0 ? "Not protected" : "Protected"),
            new("IN_1", ((IoStatus & 0x01) != 0).ToString()),
            new("IN_2", ((IoStatus & 0x02) != 0).ToString()),
            new("OUT_1", ((IoStatus & 0x04) != 0).ToString()),
            new("OUT_2", ((IoStatus & 0x08) != 0).ToString()),
            new("IO Raw", $"0x{IoStatus:X2}")
        ];
    }
}

public sealed record ReadableParameterSnapshot(IReadOnlyList<DecodedValue> Values);
