namespace MksCanControl;

public sealed class Rs485ServoClient
{
    private readonly Rs485SerialTransport _transport;
    private readonly byte _slaveAddress;
    private readonly bool _expectResponse;
    private readonly TimeSpan _timeout;

    public Rs485ServoClient(Rs485SerialTransport transport, Rs485DeviceConfig deviceConfig, TimeSpan timeout)
    {
        _transport = transport;
        _slaveAddress = checked((byte)deviceConfig.SlaveAddress);
        _expectResponse = deviceConfig.ExpectResponse;
        _timeout = timeout;
    }

    public async Task<byte[]> ReadAllConfigurationAsync(CancellationToken cancellationToken)
    {
        var packet = await RequestAsync(0x47, [], cancellationToken)
            ?? throw new TimeoutException("No reply received.");
        EnsureResponse(packet, 38);
        return packet;
    }

    public async Task<byte[]> ReadAllStatusAsync(CancellationToken cancellationToken)
    {
        var packet = await RequestAsync(0x48, [], cancellationToken)
            ?? throw new TimeoutException("No reply received.");
        EnsureResponse(packet, 31);
        return packet;
    }

    public Task<Rs485CommandReply?> SetModeAsync(WorkMode mode, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(0x82, [(byte)mode], cancellationToken);

    public Task<Rs485CommandReply?> CalibrateAsync(CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(0x80, [0x00], cancellationToken, terminalStatuses: [1, 2]);

    public Task<Rs485CommandReply?> SetCurrentAsync(ushort currentMilliAmps, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(0x83, MksServoProtocol.EncodeUInt16(currentMilliAmps), cancellationToken);

    public Task<Rs485CommandReply?> GoHomeAsync(CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(0x91, [], cancellationToken, terminalStatuses: [2]);

    public Task<Rs485CommandReply?> SetAxisZeroAsync(CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(0x92, [], cancellationToken);

    public Task<Rs485CommandReply?> ReleaseProtectionAsync(CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(0x3D, [], cancellationToken);

    public Task<Rs485CommandReply?> EmergencyStopAsync(CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(0xF7, [], cancellationToken);

    public Task<Rs485CommandReply?> RunSpeedAsync(bool clockwise, int speedRpm, byte acceleration, CancellationToken cancellationToken)
    {
        var (high, low) = MksServoProtocol.PackDirectionAndSpeed(clockwise, speedRpm);
        return ExecuteStatusCommandAsync(0xF6, [high, low, acceleration], cancellationToken);
    }

    public Task<Rs485CommandReply?> StopSpeedAsync(byte acceleration, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(0xF6, [0x00, 0x00, acceleration], cancellationToken, terminalStatuses: [2]);

    public Task<Rs485CommandReply?> MoveRelativePulsesAsync(bool clockwise, int speedRpm, byte acceleration, int pulses, CancellationToken cancellationToken)
    {
        if (pulses < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pulses), pulses, "Relative pulses must be a positive magnitude. Use direction to choose CW/CCW.");
        }

        var (high, low) = MksServoProtocol.PackDirectionAndSpeed(clockwise, speedRpm);
        var pulseBytes = Rs485ServoProtocol.EncodeUInt32(pulses);
        return ExecuteStatusCommandAsync(0xFD, [high, low, acceleration, pulseBytes[0], pulseBytes[1], pulseBytes[2], pulseBytes[3]], cancellationToken, terminalStatuses: [2, 3]);
    }

    public Task<Rs485CommandReply?> MoveAbsolutePulsesAsync(int speedRpm, byte acceleration, int absolutePulses, CancellationToken cancellationToken)
    {
        var speed = MksServoProtocol.EncodeUInt16((ushort)speedRpm);
        var pulseBytes = Rs485ServoProtocol.EncodeInt32(absolutePulses);
        return ExecuteStatusCommandAsync(0xFE, [speed[0], speed[1], acceleration, pulseBytes[0], pulseBytes[1], pulseBytes[2], pulseBytes[3]], cancellationToken, terminalStatuses: [2, 3]);
    }

    public Task<Rs485CommandReply?> MoveRelativeAxisAsync(int speedRpm, byte acceleration, int relativeAxis, CancellationToken cancellationToken)
    {
        var speed = MksServoProtocol.EncodeUInt16((ushort)speedRpm);
        var axisBytes = Rs485ServoProtocol.EncodeInt32(relativeAxis);
        return ExecuteStatusCommandAsync(0xF4, [speed[0], speed[1], acceleration, axisBytes[0], axisBytes[1], axisBytes[2], axisBytes[3]], cancellationToken, terminalStatuses: [2, 3]);
    }

    public Task<Rs485CommandReply?> MoveAbsoluteAxisAsync(int speedRpm, byte acceleration, int absoluteAxis, CancellationToken cancellationToken)
    {
        var speed = MksServoProtocol.EncodeUInt16((ushort)speedRpm);
        var axisBytes = Rs485ServoProtocol.EncodeInt32(absoluteAxis);
        return ExecuteStatusCommandAsync(0xF5, [speed[0], speed[1], acceleration, axisBytes[0], axisBytes[1], axisBytes[2], axisBytes[3]], cancellationToken, terminalStatuses: [2, 3]);
    }

    private async Task<Rs485CommandReply?> ExecuteStatusCommandAsync(
        byte commandCode,
        byte[] body,
        CancellationToken cancellationToken,
        byte[]? terminalStatuses = null)
    {
        var firstReply = await RequestAsync(commandCode, body, cancellationToken);
        if (firstReply is null)
        {
            return null;
        }

        var reply = new Rs485CommandReply(firstReply);
        if (terminalStatuses is null || reply.Status is null || terminalStatuses.Contains(reply.Status.Value))
        {
            return reply;
        }

        var terminalPacket = await _transport.ReceiveAsync(
            packet =>
                packet.Length >= 5 &&
                packet[0] == Rs485ServoProtocol.ResponseHead &&
                packet[1] == _slaveAddress &&
                packet[2] == commandCode &&
                Rs485ServoProtocol.HasValidChecksum(packet) &&
                terminalStatuses.Contains(packet[3]),
            _timeout,
            cancellationToken);

        return terminalPacket is null ? reply : new Rs485CommandReply(terminalPacket);
    }

    private async Task<byte[]?> RequestAsync(byte commandCode, byte[] body, CancellationToken cancellationToken)
    {
        var packet = Rs485ServoProtocol.BuildPacket(_slaveAddress, commandCode, body);
        await _transport.SendAsync(packet, cancellationToken);

        if (!_expectResponse || _slaveAddress == 0)
        {
            return null;
        }

        return await _transport.ReceiveAsync(
            response =>
                response.Length >= 4 &&
                response[0] == Rs485ServoProtocol.ResponseHead &&
                response[1] == _slaveAddress &&
                response[2] == commandCode &&
                Rs485ServoProtocol.HasValidChecksum(response),
            _timeout,
            cancellationToken);
    }

    private static void EnsureResponse(byte[] packet, int expectedLength)
    {
        if (packet.Length != expectedLength)
        {
            throw new InvalidOperationException($"Unexpected packet length for command 0x{packet[2]:X2}. Expected {expectedLength}, got {packet.Length}.");
        }
    }
}
