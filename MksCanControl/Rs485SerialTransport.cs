using System.IO.Ports;

namespace MksCanControl;

public sealed class Rs485SerialTransport : IAsyncDisposable
{
    private readonly Rs485Config _config;
    private SerialPort? _serialPort;

    public event EventHandler<CanTraceEntry>? TraceReceived;

    public Rs485SerialTransport(Rs485Config config)
    {
        _config = config;
    }

    public Task OpenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_serialPort?.IsOpen == true)
        {
            return Task.CompletedTask;
        }

        _serialPort = new SerialPort(_config.PortName, _config.SerialBaudRate, Parity.None, 8, StopBits.One)
        {
            ReadTimeout = Math.Max(50, _config.CommandTimeoutMs),
            WriteTimeout = Math.Max(50, _config.CommandTimeoutMs),
            DtrEnable = false,
            RtsEnable = false
        };

        EmitTrace(CanTraceKind.Info, $"Opening RS485 port {_config.PortName} at {_config.SerialBaudRate} baud");
        _serialPort.Open();
        FlushInput();
        return Task.CompletedTask;
    }

    public Task SendAsync(byte[] packet, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureOpen();

        _serialPort!.Write(packet, 0, packet.Length);
        EmitTrace(CanTraceKind.FrameTx, Convert.ToHexString(packet));
        return Task.CompletedTask;
    }

    public async Task<byte[]?> ReceiveAsync(Func<byte[], bool> predicate, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var packet = await ReadPacketAsync(deadline, cancellationToken);
            if (packet is null)
            {
                continue;
            }

            EmitTrace(CanTraceKind.FrameRx, Convert.ToHexString(packet));
            if (predicate(packet))
            {
                return packet;
            }
        }

        return null;
    }

    public ValueTask DisposeAsync()
    {
        if (_serialPort is not null)
        {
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

    private async Task<byte[]?> ReadPacketAsync(DateTime deadlineUtc, CancellationToken cancellationToken)
    {
        while (DateTime.UtcNow < deadlineUtc)
        {
            var first = await ReadByteAsync(deadlineUtc, cancellationToken);
            if (first is null)
            {
                return null;
            }

            if (first.Value != Rs485ServoProtocol.ResponseHead)
            {
                EmitTrace(CanTraceKind.TextRx, $"0x{first.Value:X2}");
                continue;
            }

            var address = await ReadByteAsync(deadlineUtc, cancellationToken);
            var code = await ReadByteAsync(deadlineUtc, cancellationToken);
            if (address is null || code is null)
            {
                return null;
            }

            var length = Rs485ServoProtocol.GetResponseLength(code.Value);
            var packet = new byte[length];
            packet[0] = first.Value;
            packet[1] = address.Value;
            packet[2] = code.Value;

            for (var i = 3; i < length; i++)
            {
                var next = await ReadByteAsync(deadlineUtc, cancellationToken);
                if (next is null)
                {
                    return null;
                }

                packet[i] = next.Value;
            }

            return packet;
        }

        return null;
    }

    private async Task<byte?> ReadByteAsync(DateTime deadlineUtc, CancellationToken cancellationToken)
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
                    var value = _serialPort.ReadByte();
                    return value < 0 ? (byte?)null : (byte)value;
                }
                catch (TimeoutException)
                {
                    return null;
                }
            },
            cancellationToken);
    }

    private void EnsureOpen()
    {
        if (_serialPort?.IsOpen != true)
        {
            throw new InvalidOperationException("The RS485 transport is not open.");
        }
    }

    private void EmitTrace(CanTraceKind kind, string message) =>
        TraceReceived?.Invoke(this, new CanTraceEntry(DateTime.UtcNow, kind, message, null));
}
