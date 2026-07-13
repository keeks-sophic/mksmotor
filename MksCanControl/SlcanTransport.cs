using System.Globalization;
using System.IO.Ports;
using System.Text;

namespace MksCanControl;

public sealed class SlcanTransport : ICanTransport
{
    private readonly SlcanConfig _config;
    private SerialPort? _serialPort;

    public event EventHandler<CanTraceEntry>? TraceReceived;

    public SlcanTransport(SlcanConfig config)
    {
        _config = config;
    }

    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_serialPort?.IsOpen == true)
        {
            return;
        }

        _serialPort = new SerialPort(_config.PortName, _config.SerialBaudRate)
        {
            NewLine = "\r",
            Encoding = Encoding.ASCII,
            ReadTimeout = Math.Max(50, _config.CommandTimeoutMs),
            WriteTimeout = Math.Max(50, _config.CommandTimeoutMs),
            DtrEnable = true,
            RtsEnable = true
        };

        EmitTrace(CanTraceKind.Info, $"Opening serial port {_config.PortName} at {_config.SerialBaudRate} baud, CAN {_config.CanBitRateKbps} kbps");
        _serialPort.Open();
        await Task.Delay(150, cancellationToken);
        FlushInput();
        WriteControl("C");

        if (_config.SetBitRateOnConnect)
        {
            WriteControl(MapBitRate(_config.CanBitRateKbps));
        }

        WriteControl("O");
    }

    public Task SendAsync(CanFrame frame, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureOpen();

        if (frame.Id is < 0 or > 0x7FF)
        {
            throw new ArgumentOutOfRangeException(nameof(frame), frame.Id, "CAN ID must fit in a standard 11-bit frame.");
        }

        if (frame.Data.Length > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(frame), "MKS commands require up to 8 data bytes.");
        }

        var payloadHex = Convert.ToHexString(frame.Data);
        var message = $"t{frame.Id:X3}{frame.Data.Length:X1}{payloadHex}\r";
        _serialPort!.Write(message);
        EmitTrace(CanTraceKind.FrameTx, frame.ToString(), frame);
        return Task.CompletedTask;
    }

    public async Task<CanFrame?> ReceiveAsync(
        Func<CanFrame, bool> predicate,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var line = await ReadLineAsync(deadline, cancellationToken);
            if (line is null)
            {
                continue;
            }

            if (!TryParseFrame(line, out var frame))
            {
                EmitTrace(CanTraceKind.TextRx, line);
                continue;
            }

            EmitTrace(CanTraceKind.FrameRx, frame.ToString(), frame);

            if (predicate(frame))
            {
                return frame;
            }
        }

        return null;
    }

    public ValueTask DisposeAsync()
    {
        if (_serialPort is not null)
        {
            try
            {
                if (_serialPort.IsOpen)
                {
                    WriteControl("C");
                }
            }
            catch
            {
            }

            _serialPort.Dispose();
            _serialPort = null;
        }

        return ValueTask.CompletedTask;
    }

    private void FlushInput()
    {
        try
        {
            _serialPort!.DiscardInBuffer();
        }
        catch
        {
        }
    }

    private void EnsureOpen()
    {
        if (_serialPort?.IsOpen != true)
        {
            throw new InvalidOperationException("The SLCAN transport is not open.");
        }
    }

    private static string MapBitRate(int kbps) =>
        kbps switch
        {
            125 => "S4",
            250 => "S5",
            500 => "S6",
            1000 => "S8",
            _ => throw new ArgumentOutOfRangeException(nameof(kbps), kbps, "Supported SLCAN bit rates are 125, 250, 500, and 1000 kbps.")
        };

    private async Task<string?> ReadLineAsync(DateTime deadlineUtc, CancellationToken cancellationToken)
    {
        var remaining = deadlineUtc - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            return null;
        }

        return await Task.Run(
            () =>
            {
                try
                {
                    _serialPort!.ReadTimeout = (int)Math.Max(20, remaining.TotalMilliseconds);
                    return _serialPort.ReadLine().Trim();
                }
                catch (TimeoutException)
                {
                    return null;
                }
            },
            cancellationToken);
    }

    private static bool TryParseFrame(string raw, out CanFrame frame)
    {
        frame = null!;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        if (!raw.StartsWith('t'))
        {
            return false;
        }

        if (raw.Length < 5)
        {
            return false;
        }

        try
        {
            var id = int.Parse(raw.Substring(1, 3), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var dlc = int.Parse(raw.Substring(4, 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var dataHex = raw.Substring(5);
            if (dataHex.Length < dlc * 2)
            {
                return false;
            }

            var data = Convert.FromHexString(dataHex.AsSpan(0, dlc * 2));
            frame = new CanFrame(id, data);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void WriteControl(string command)
    {
        EnsureOpenStateForWrite();
        _serialPort!.Write($"{command}\r");
        EmitTrace(CanTraceKind.ControlTx, command);
        var response = TryReadControlResponse();
        if (response is null)
        {
            EmitTrace(CanTraceKind.ControlRx, $"(no visible ack for {command})");
            return;
        }

        EmitTrace(CanTraceKind.ControlRx, response);

        if (response != "\a" && !string.IsNullOrEmpty(response))
        {
            throw new InvalidOperationException($"SLCAN adapter rejected '{command}' with '{response}'.");
        }
    }

    private string? TryReadControlResponse()
    {
        try
        {
            return _serialPort!.ReadLine().Trim();
        }
        catch (TimeoutException)
        {
            // Some CANable/SLCAN firmware variants do not emit a visible ack for control commands.
            return null;
        }
    }

    private void EnsureOpenStateForWrite()
    {
        if (_serialPort?.IsOpen != true)
        {
            throw new InvalidOperationException("Serial port is not open.");
        }
    }

    private void EmitTrace(CanTraceKind kind, string message, CanFrame? frame = null) =>
        TraceReceived?.Invoke(this, new CanTraceEntry(DateTime.UtcNow, kind, message, frame));
}
