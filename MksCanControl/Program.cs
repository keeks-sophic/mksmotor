using System.Globalization;
using System.Windows.Forms;

namespace MksCanControl;

internal static class Program
{
    [STAThread]
    public static async Task<int> Main(string[] args)
    {
        try
        {
            var configPath = Path.Combine(AppContext.BaseDirectory, "mkscan.json");
            if (args.Length == 0 || args[0].Equals("ui", StringComparison.OrdinalIgnoreCase))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(configPath));
                return 0;
            }

            var parsed = ParseArgs(args);
            if (parsed.Command is null || parsed.Command.Equals("help", StringComparison.OrdinalIgnoreCase))
            {
                PrintHelp();
                return 0;
            }

            configPath = parsed.Options.GetValueOrDefault("config") ?? configPath;
            var config = AppConfig.Load(configPath);
            config = ApplyOverrides(config, parsed.Options);

            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                cts.Cancel();
            };

            await using var transport = new SlcanTransport(config.Slcan);
            await transport.OpenAsync(cts.Token);

            var client = new MksServoClient(
                transport,
                config.Device,
                TimeSpan.FromMilliseconds(config.Slcan.CommandTimeoutMs));

            await ExecuteCommandAsync(client, parsed.Command, parsed.Options, cts.Token);
            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Operation cancelled.");
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static async Task ExecuteCommandAsync(
        MksServoClient client,
        string command,
        IReadOnlyDictionary<string, string?> options,
        CancellationToken cancellationToken)
    {
        switch (command.ToLowerInvariant())
        {
            case "read-encoder":
            {
                var value = await client.ReadEncoderCarryValueAsync(cancellationToken);
                Console.WriteLine($"Carry: {value.Carry}");
                Console.WriteLine($"Value: 0x{value.Value:X4}");
                Console.WriteLine($"Combined: {value.Combined}");
                break;
            }
            case "read-axis":
                Console.WriteLine(await client.ReadAxisAsync(cancellationToken));
                break;
            case "read-raw-axis":
                Console.WriteLine(await client.ReadRawAxisAsync(cancellationToken));
                break;
            case "read-speed":
                Console.WriteLine($"{await client.ReadSpeedAsync(cancellationToken)} RPM");
                break;
            case "read-io":
            {
                var status = await client.ReadIoStatusAsync(cancellationToken);
                Console.WriteLine($"Raw: 0x{status:X2}");
                Console.WriteLine($"IN_1: {((status & 0x01) != 0)}");
                Console.WriteLine($"IN_2: {((status & 0x02) != 0)}");
                Console.WriteLine($"OUT_1: {((status & 0x04) != 0)}");
                Console.WriteLine($"OUT_2: {((status & 0x08) != 0)}");
                break;
            }
            case "read-en":
                Console.WriteLine((await client.ReadEnStatusAsync(cancellationToken)) == 0 ? "Disabled" : "Enabled");
                break;
            case "read-protection":
                Console.WriteLine((await client.ReadProtectionStatusAsync(cancellationToken)) == 0 ? "Not protected" : "Protected");
                break;
            case "release-protection":
                PrintReply(await client.ReleaseProtectionAsync(cancellationToken));
                break;
            case "restart":
                PrintReply(await client.RestartAsync(cancellationToken));
                break;
            case "set-mode":
                PrintReply(await client.SetModeAsync(ParseWorkMode(GetRequired(options, "mode")), cancellationToken));
                break;
            case "set-current":
                PrintReply(await client.SetCurrentAsync((ushort)ParseInt32(GetRequired(options, "ma")), cancellationToken));
                break;
            case "set-response":
                PrintReply(await client.SetResponseModeAsync(ParseBool(GetRequired(options, "respond")), ParseBool(GetRequired(options, "active")), cancellationToken));
                break;
            case "set-home":
                PrintReply(await client.SetHomeAsync(
                    new HomeSettings(
                        TriggerHigh: ParseLevel(GetRequired(options, "trigger")),
                        CounterClockwise: ParseDirection(GetRequired(options, "dir")),
                        SpeedRpm: (ushort)ParseInt32(GetRequired(options, "speed")),
                        EndLimitEnabled: ParseBool(GetRequired(options, "end-limit")),
                        NoLimitMode: GetRequired(options, "mode").Equals("nolimit", StringComparison.OrdinalIgnoreCase)),
                    cancellationToken));
                break;
            case "home":
                PrintReply(await client.GoHomeAsync(cancellationToken));
                break;
            case "set-zero":
                PrintReply(await client.SetAxisZeroAsync(cancellationToken));
                break;
            case "set-nolimit-home":
                PrintReply(await client.SetNoLimitHomeAsync(
                    unchecked((uint)ParseInt32(GetRequired(options, "return"))),
                    (ushort)ParseInt32(GetRequired(options, "ma")),
                    cancellationToken));
                break;
            case "set-zero-mode":
                PrintReply(await client.SetZeroModeAsync(
                    ParseZeroMode(GetRequired(options, "mode")),
                    ParseZeroEnable(GetRequired(options, "set-zero")),
                    (byte)ParseInt32(GetRequired(options, "speed")),
                    ParseDirection(GetRequired(options, "dir")),
                    cancellationToken));
                break;
            case "set-protection":
                PrintReply(await client.SetProtectionConfigAsync(
                    ParseBool(GetRequired(options, "go-zero")),
                    ParseBool(GetRequired(options, "position-protect")),
                    (ushort)ParseInt32(GetRequired(options, "time")),
                    (ushort)ParseInt32(GetRequired(options, "errors")),
                    cancellationToken));
                break;
            case "estop":
                PrintReply(await client.EmergencyStopAsync(cancellationToken));
                break;
            case "speed-run":
                PrintReply(await client.RunSpeedAsync(
                    clockwise: ParseDirection(GetRequired(options, "dir")),
                    speedRpm: ParseInt32(GetRequired(options, "speed")),
                    acceleration: (byte)ParseInt32(GetRequired(options, "acc")),
                    cancellationToken));
                break;
            case "speed-stop":
                PrintReply(await client.StopSpeedAsync((byte)ParseInt32(GetRequired(options, "acc")), cancellationToken));
                break;
            case "move-rel-pulses":
                PrintReply(await client.MoveRelativePulsesAsync(
                    clockwise: ParseDirection(GetRequired(options, "dir")),
                    speedRpm: ParseInt32(GetRequired(options, "speed")),
                    acceleration: (byte)ParseInt32(GetRequired(options, "acc")),
                    pulses: ParseInt32(GetRequired(options, "pulses")),
                    cancellationToken));
                break;
            case "stop-rel-pulses":
                PrintReply(await client.StopRelativePulsesAsync((byte)ParseInt32(GetRequired(options, "acc")), cancellationToken));
                break;
            case "move-abs-pulses":
                PrintReply(await client.MoveAbsolutePulsesAsync(
                    speedRpm: ParseInt32(GetRequired(options, "speed")),
                    acceleration: (byte)ParseInt32(GetRequired(options, "acc")),
                    absolutePulses: ParseInt32(GetRequired(options, "axis")),
                    cancellationToken));
                break;
            case "stop-abs-pulses":
                PrintReply(await client.StopAbsolutePulsesAsync((byte)ParseInt32(GetRequired(options, "acc")), cancellationToken));
                break;
            case "move-rel-axis":
                PrintReply(await client.MoveRelativeAxisAsync(
                    speedRpm: ParseInt32(GetRequired(options, "speed")),
                    acceleration: (byte)ParseInt32(GetRequired(options, "acc")),
                    relativeAxis: ParseInt32(GetRequired(options, "axis")),
                    cancellationToken));
                break;
            case "stop-rel-axis":
                PrintReply(await client.StopRelativeAxisAsync((byte)ParseInt32(GetRequired(options, "acc")), cancellationToken));
                break;
            case "move-abs-axis":
                PrintReply(await client.MoveAbsoluteAxisAsync(
                    speedRpm: ParseInt32(GetRequired(options, "speed")),
                    acceleration: (byte)ParseInt32(GetRequired(options, "acc")),
                    absoluteAxis: ParseInt32(GetRequired(options, "axis")),
                    cancellationToken));
                break;
            case "stop-abs-axis":
                PrintReply(await client.StopAbsoluteAxisAsync((byte)ParseInt32(GetRequired(options, "acc")), cancellationToken));
                break;
            case "read-param":
            {
                var raw = await client.ReadSystemParameterAsync((byte)ParseInt32(GetRequired(options, "code")), cancellationToken);
                Console.WriteLine(raw is null ? "No reply received." : string.Join(" ", raw.Select(static b => b.ToString("X2"))));
                break;
            }
            default:
                throw new ArgumentException($"Unknown command '{command}'. Run 'help' to see available commands.");
        }
    }

    private static AppConfig ApplyOverrides(AppConfig config, IReadOnlyDictionary<string, string?> options)
    {
        var port = options.GetValueOrDefault("port") ?? config.Slcan.PortName;
        var canId = options.TryGetValue("can-id", out var canIdText) ? ParseInt32(canIdText!) : config.Device.CanId;
        var timeoutMs = options.TryGetValue("timeout-ms", out var timeoutText) ? ParseInt32(timeoutText!) : config.Slcan.CommandTimeoutMs;
        var expectResponse = options.TryGetValue("expect-response", out var responseText) ? ParseBool(responseText!) : config.Device.ExpectResponse;

        return new AppConfig
        {
            Slcan = new SlcanConfig
            {
                PortName = port,
                SerialBaudRate = config.Slcan.SerialBaudRate,
                CanBitRateKbps = config.Slcan.CanBitRateKbps,
                SetBitRateOnConnect = config.Slcan.SetBitRateOnConnect,
                CommandTimeoutMs = timeoutMs
            },
            Device = new DeviceConfig
            {
                CanId = canId,
                ExpectResponse = expectResponse
            }
        };
    }

    private static void PrintReply(CommandReply? reply)
    {
        if (reply is null)
        {
            Console.WriteLine("Command sent. Response disabled or not received.");
            return;
        }

        Console.WriteLine($"Code: 0x{reply.Code:X2}");
        Console.WriteLine(reply.Status is null ? "No status byte returned." : $"Status: {reply.Status.Value}");
        Console.WriteLine($"Frame: {reply.Frame}");
    }

    private static ParsedArguments ParseArgs(string[] args)
    {
        if (args.Length == 0)
        {
            return new ParsedArguments(null, new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase));
        }

        var command = args[0];
        var options = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        for (var i = 1; i < args.Length; i++)
        {
            var token = args[i];
            if (!token.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            var key = token[2..];
            string? value = null;
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                value = args[++i];
            }
            else
            {
                value = "true";
            }

            options[key] = value;
        }

        return new ParsedArguments(command, options);
    }

    private static void PrintHelp()
    {
        Console.WriteLine(
"""
MKS SERVO42D/57D CAN CLI

Usage:
  dotnet run
  dotnet run -- ui
  dotnet run -- <command> [options]

Global options:
  --config <path>            Config file, default is mkscan.json next to the app.
  --port <COMx>              Override the SLCAN serial port.
  --can-id <id>              Override the 11-bit CAN ID, supports decimal or 0x-prefixed hex.
  --timeout-ms <ms>          Override command timeout.
  --expect-response <bool>   Set false for broadcast/group commands that do not reply.

Manual notes:
  Part 6 commands require the motor to be in a serial work mode: SR_OPEN, SR_CLOSE, or SR_VFOC.
  The app uses standard 11-bit CAN frames and the manual checksum rule:
  checksum = (canId + payload bytes excluding checksum) & 0xFF

Read commands:
  read-encoder
  read-axis
  read-raw-axis
  read-speed
  read-io
  read-en
  read-protection
  read-param --code 0x82

Setup commands:
  set-mode --mode sr-vfoc
  set-current --ma 1600
  set-response --respond true --active true
  set-home --trigger low --dir cw --speed 200 --end-limit true --mode limit
  set-nolimit-home --return 0x2000 --ma 400
  set-zero-mode --mode near --set-zero keep --speed 2 --dir cw
  set-protection --go-zero false --position-protect true --time 10 --errors 28000
  set-zero
  release-protection
  restart

Motion commands:
  home
  estop
  speed-run --dir ccw --speed 320 --acc 2
  speed-stop --acc 2
  move-rel-pulses --dir ccw --speed 320 --acc 2 --pulses 64000
  stop-rel-pulses --acc 4
  move-abs-pulses --speed 600 --acc 2 --axis 0x4000
  stop-abs-pulses --acc 4
  move-rel-axis --speed 600 --acc 2 --axis -0x4000
  stop-rel-axis --acc 4
  move-abs-axis --speed 600 --acc 2 --axis 0x4000
  stop-abs-axis --acc 4
""");
    }

    private static string GetRequired(IReadOnlyDictionary<string, string?> options, string key) =>
        options.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new ArgumentException($"Missing required option '--{key}'.");

    private static int ParseInt32(string text)
    {
        if (text.StartsWith("-0x", StringComparison.OrdinalIgnoreCase))
        {
            return -int.Parse(text[3..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return int.Parse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        return int.Parse(text, CultureInfo.InvariantCulture);
    }

    private static bool ParseBool(string text) =>
        bool.TryParse(text, out var value)
            ? value
            : text switch
            {
                "1" => true,
                "0" => false,
                _ => throw new ArgumentException($"Invalid boolean value '{text}'.")
            };

    private static bool ParseDirection(string text) =>
        text.Equals("cw", StringComparison.OrdinalIgnoreCase);

    private static bool ParseLevel(string text) =>
        text.Equals("high", StringComparison.OrdinalIgnoreCase);

    private static WorkMode ParseWorkMode(string text) =>
        text.ToLowerInvariant() switch
        {
            "cr-open" => WorkMode.CrOpen,
            "cr-close" => WorkMode.CrClose,
            "cr-vfoc" => WorkMode.CrVfoc,
            "sr-open" => WorkMode.SrOpen,
            "sr-close" => WorkMode.SrClose,
            "sr-vfoc" => WorkMode.SrVfoc,
            _ => throw new ArgumentException($"Unsupported mode '{text}'.")
        };

    private static byte ParseZeroMode(string text) =>
        text.ToLowerInvariant() switch
        {
            "disable" => 0,
            "dir" => 1,
            "near" => 2,
            _ => throw new ArgumentException($"Unsupported zero mode '{text}'.")
        };

    private static byte ParseZeroEnable(string text) =>
        text.ToLowerInvariant() switch
        {
            "clear" => 0,
            "set" => 1,
            "keep" => 2,
            _ => throw new ArgumentException($"Unsupported zero action '{text}'.")
        };

    private sealed record ParsedArguments(string? Command, Dictionary<string, string?> Options);
}
