using System.Text.Json;

namespace MksCanControl;

public sealed class AppConfig
{
    public SlcanConfig Slcan { get; init; } = new();
    public DeviceConfig Device { get; init; } = new();
    public Rs485Config Rs485 { get; init; } = new();
    public Rs485DeviceConfig Rs485Device { get; init; } = new();

    public static AppConfig Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"Config file '{path}' was not found. Copy 'mkscan.example.json' to '{Path.GetFileName(path)}' and edit it first.",
                path);
        }

        var json = File.ReadAllText(path);
        var config = JsonSerializer.Deserialize<AppConfig>(
            json,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

        return config ?? throw new InvalidOperationException("Unable to read configuration.");
    }

    public void Save(string path)
    {
        var json = JsonSerializer.Serialize(
            this,
            new JsonSerializerOptions
            {
                WriteIndented = true
            });

        File.WriteAllText(path, json);
    }
}

public sealed class SlcanConfig
{
    public string PortName { get; init; } = "COM5";
    public int SerialBaudRate { get; init; } = 115200;
    public int CanBitRateKbps { get; init; } = 500;
    public bool SetBitRateOnConnect { get; init; } = true;
    public int CommandTimeoutMs { get; init; } = 1000;
}

public sealed class DeviceConfig
{
    public int CanId { get; init; } = 0x01;
    public bool ExpectResponse { get; init; } = true;
}

public sealed class Rs485Config
{
    public string PortName { get; init; } = "COM6";
    public int SerialBaudRate { get; init; } = 115200;
    public int CommandTimeoutMs { get; init; } = 1000;
}

public sealed class Rs485DeviceConfig
{
    public int SlaveAddress { get; init; } = 0x01;
    public bool ExpectResponse { get; init; } = true;
}
