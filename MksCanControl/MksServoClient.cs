namespace MksCanControl;

public sealed class MksServoClient
{
    private readonly ICanTransport _transport;
    private readonly int _canId;
    private readonly bool _expectResponse;
    private readonly TimeSpan _timeout;

    public MksServoClient(ICanTransport transport, DeviceConfig deviceConfig, TimeSpan timeout)
    {
        _transport = transport;
        _canId = deviceConfig.CanId;
        _expectResponse = deviceConfig.ExpectResponse;
        _timeout = timeout;
    }

    public async Task<EncoderCarryValue> ReadEncoderCarryValueAsync(CancellationToken cancellationToken)
    {
        var frame = await RequestAsync(MksServoProtocol.ReadEncoderCarryCode, [], cancellationToken)
            ?? throw new TimeoutException("No reply received.");

        EnsureDataLength(frame, 8);
        return new EncoderCarryValue(
            MksServoProtocol.ReadInt32BigEndian(frame.Data.AsSpan(1, 4)),
            MksServoProtocol.ReadUInt16BigEndian(frame.Data.AsSpan(5, 2)));
    }

    public async Task<long> ReadAxisAsync(CancellationToken cancellationToken)
    {
        var frame = await RequestAsync(MksServoProtocol.ReadAxisCode, [], cancellationToken)
            ?? throw new TimeoutException("No reply received.");

        EnsureDataLength(frame, 8);
        return MksServoProtocol.ReadInt48BigEndian(frame.Data.AsSpan(1, 6));
    }

    public async Task<long> ReadRawAxisAsync(CancellationToken cancellationToken)
    {
        var frame = await RequestAsync(0x35, [], cancellationToken)
            ?? throw new TimeoutException("No reply received.");

        EnsureDataLength(frame, 8);
        return MksServoProtocol.ReadInt48BigEndian(frame.Data.AsSpan(1, 6));
    }

    public async Task<short> ReadSpeedAsync(CancellationToken cancellationToken)
    {
        var frame = await RequestAsync(MksServoProtocol.ReadSpeedCode, [], cancellationToken)
            ?? throw new TimeoutException("No reply received.");

        EnsureDataLength(frame, 4);
        return MksServoProtocol.ReadInt16BigEndian(frame.Data.AsSpan(1, 2));
    }

    public async Task<byte> ReadIoStatusAsync(CancellationToken cancellationToken)
    {
        var frame = await RequestAsync(MksServoProtocol.ReadIoStatusCode, [], cancellationToken)
            ?? throw new TimeoutException("No reply received.");

        EnsureDataLength(frame, 3);
        return frame.Data[1];
    }

    public async Task<byte> ReadEnStatusAsync(CancellationToken cancellationToken)
    {
        var frame = await RequestAsync(MksServoProtocol.ReadEnStatusCode, [], cancellationToken)
            ?? throw new TimeoutException("No reply received.");

        EnsureDataLength(frame, 3);
        return frame.Data[1];
    }

    public async Task<byte> ReadProtectionStatusAsync(CancellationToken cancellationToken)
    {
        var frame = await RequestAsync(MksServoProtocol.ReadProtectionCode, [], cancellationToken)
            ?? throw new TimeoutException("No reply received.");

        EnsureDataLength(frame, 3);
        return frame.Data[1];
    }

    public Task<CommandReply?> ReleaseProtectionAsync(CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.ReleaseProtectionCode, [], cancellationToken);

    public Task<CommandReply?> RestartAsync(CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.RestartCode, [], cancellationToken);

    public Task<CommandReply?> SetModeAsync(WorkMode mode, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.SetModeCode, [(byte)mode], cancellationToken);

    public Task<CommandReply?> SetCurrentAsync(ushort currentMilliAmps, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.SetCurrentCode, MksServoProtocol.EncodeUInt16(currentMilliAmps), cancellationToken);

    public Task<CommandReply?> SetResponseModeAsync(bool respond, bool active, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.SetResponseCode, [(byte)(respond ? 1 : 0), (byte)(active ? 1 : 0)], cancellationToken);

    public Task<CommandReply?> SetHomeAsync(HomeSettings settings, CancellationToken cancellationToken)
    {
        var speed = MksServoProtocol.EncodeUInt16(settings.SpeedRpm);
        return ExecuteStatusCommandAsync(
            MksServoProtocol.SetHomeParametersCode,
            [(byte)(settings.TriggerHigh ? 1 : 0), (byte)(settings.CounterClockwise ? 1 : 0), speed[0], speed[1], (byte)(settings.EndLimitEnabled ? 1 : 0), (byte)(settings.NoLimitMode ? 1 : 0)],
            cancellationToken);
    }

    public Task<CommandReply?> GoHomeAsync(CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.GoHomeCode, [], cancellationToken, terminalStatuses: [2, 3]);

    public Task<CommandReply?> SetAxisZeroAsync(CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.SetAxisZeroCode, [], cancellationToken);

    public Task<CommandReply?> SetNoLimitHomeAsync(uint returnValue, ushort currentMilliAmps, CancellationToken cancellationToken)
    {
        var ret = BitConverter.GetBytes(returnValue);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(ret);
        }

        var current = MksServoProtocol.EncodeUInt16(currentMilliAmps);
        return ExecuteStatusCommandAsync(
            MksServoProtocol.SetNoLimitHomeCode,
            [ret[0], ret[1], ret[2], ret[3], current[0], current[1]],
            cancellationToken);
    }

    public Task<CommandReply?> SetZeroModeAsync(byte mode, byte enable, byte speed, bool counterClockwise, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.SetZeroModeCode, [mode, enable, speed, (byte)(counterClockwise ? 1 : 0)], cancellationToken);

    public Task<CommandReply?> SetProtectionConfigAsync(bool enTriggeredGoZero, bool positionProtection, ushort timeUnits, ushort errorThreshold, CancellationToken cancellationToken)
    {
        var times = MksServoProtocol.EncodeUInt16(timeUnits);
        var errors = MksServoProtocol.EncodeUInt16(errorThreshold);
        var control = (byte)(((enTriggeredGoZero ? 1 : 0) << 1) | (positionProtection ? 1 : 0));
        return ExecuteStatusCommandAsync(MksServoProtocol.SetProtectionConfigCode, [control, times[0], times[1], errors[0], errors[1]], cancellationToken);
    }

    public Task<CommandReply?> EmergencyStopAsync(CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.EmergencyStopCode, [], cancellationToken);

    public Task<CommandReply?> RunSpeedAsync(bool clockwise, int speedRpm, byte acceleration, CancellationToken cancellationToken)
    {
        var (high, low) = MksServoProtocol.PackDirectionAndSpeed(clockwise, speedRpm);
        return ExecuteStatusCommandAsync(MksServoProtocol.SpeedModeCode, [high, low, acceleration], cancellationToken);
    }

    public Task<CommandReply?> StopSpeedAsync(byte acceleration, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.SpeedModeCode, [0x00, 0x00, acceleration], cancellationToken, terminalStatuses: [2]);

    public Task<CommandReply?> MoveRelativePulsesAsync(bool clockwise, int speedRpm, byte acceleration, int pulses, CancellationToken cancellationToken)
    {
        var (high, low) = MksServoProtocol.PackDirectionAndSpeed(clockwise, speedRpm);
        var pulseBytes = MksServoProtocol.EncodeUInt24(pulses);
        return ExecuteStatusCommandAsync(MksServoProtocol.RelativePulseCode, [high, low, acceleration, pulseBytes[0], pulseBytes[1], pulseBytes[2]], cancellationToken, terminalStatuses: [2, 3]);
    }

    public Task<CommandReply?> StopRelativePulsesAsync(byte acceleration, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.RelativePulseCode, [0x00, 0x00, acceleration, 0x00, 0x00, 0x00], cancellationToken, terminalStatuses: [2, 3]);

    public Task<CommandReply?> MoveAbsolutePulsesAsync(int speedRpm, byte acceleration, int absolutePulses, CancellationToken cancellationToken)
    {
        var speed = MksServoProtocol.EncodeUInt16((ushort)speedRpm);
        var axis = MksServoProtocol.EncodeInt24(absolutePulses);
        return ExecuteStatusCommandAsync(MksServoProtocol.AbsolutePulseCode, [speed[0], speed[1], acceleration, axis[0], axis[1], axis[2]], cancellationToken, terminalStatuses: [2, 3]);
    }

    public Task<CommandReply?> StopAbsolutePulsesAsync(byte acceleration, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.AbsolutePulseCode, [0x00, 0x00, acceleration, 0x00, 0x00, 0x00], cancellationToken, terminalStatuses: [2, 3]);

    public Task<CommandReply?> MoveRelativeAxisAsync(int speedRpm, byte acceleration, int relativeAxis, CancellationToken cancellationToken)
    {
        var speed = MksServoProtocol.EncodeUInt16((ushort)speedRpm);
        var axis = MksServoProtocol.EncodeInt24(relativeAxis);
        return ExecuteStatusCommandAsync(MksServoProtocol.RelativeAxisCode, [speed[0], speed[1], acceleration, axis[0], axis[1], axis[2]], cancellationToken, terminalStatuses: [2, 3]);
    }

    public Task<CommandReply?> StopRelativeAxisAsync(byte acceleration, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.RelativeAxisCode, [0x00, 0x00, acceleration, 0x00, 0x00, 0x00], cancellationToken, terminalStatuses: [2, 3]);

    public Task<CommandReply?> MoveAbsoluteAxisAsync(int speedRpm, byte acceleration, int absoluteAxis, CancellationToken cancellationToken)
    {
        var speed = MksServoProtocol.EncodeUInt16((ushort)speedRpm);
        var axis = MksServoProtocol.EncodeInt24(absoluteAxis);
        return ExecuteStatusCommandAsync(MksServoProtocol.AbsoluteAxisCode, [speed[0], speed[1], acceleration, axis[0], axis[1], axis[2]], cancellationToken, terminalStatuses: [2, 3]);
    }

    public Task<CommandReply?> StopAbsoluteAxisAsync(byte acceleration, CancellationToken cancellationToken) =>
        ExecuteStatusCommandAsync(MksServoProtocol.AbsoluteAxisCode, [0x00, 0x00, acceleration, 0x00, 0x00, 0x00], cancellationToken, terminalStatuses: [2, 3]);

    public async Task<byte[]?> ReadSystemParameterAsync(byte parameterCode, CancellationToken cancellationToken)
    {
        var frame = await RequestAsync(0x00, [parameterCode], cancellationToken);
        return frame?.Data;
    }

    private async Task<CommandReply?> ExecuteStatusCommandAsync(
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

        var reply = new CommandReply(firstReply);
        if (terminalStatuses is null || reply.Status is null || terminalStatuses.Contains(reply.Status.Value))
        {
            return reply;
        }

        var terminalFrame = await _transport.ReceiveAsync(
            frame =>
                frame.Id == _canId &&
                frame.Data.Length >= 3 &&
                frame.Data[0] == commandCode &&
                MksServoProtocol.HasValidChecksum(frame) &&
                terminalStatuses.Contains(frame.Data[1]),
            _timeout,
            cancellationToken);

        return terminalFrame is null ? reply : new CommandReply(terminalFrame);
    }

    private async Task<CanFrame?> RequestAsync(byte commandCode, byte[] body, CancellationToken cancellationToken)
    {
        var payloadWithoutChecksum = new byte[body.Length + 1];
        payloadWithoutChecksum[0] = commandCode;
        Array.Copy(body, 0, payloadWithoutChecksum, 1, body.Length);

        var frame = new CanFrame(_canId, MksServoProtocol.BuildPayload(_canId, payloadWithoutChecksum));
        await _transport.SendAsync(frame, cancellationToken);

        if (!_expectResponse)
        {
            return null;
        }

        return await _transport.ReceiveAsync(
            response =>
                response.Id == _canId &&
                response.Data.Length >= 2 &&
                response.Data[0] == commandCode &&
                MksServoProtocol.HasValidChecksum(response),
            _timeout,
            cancellationToken);
    }

    private static void EnsureDataLength(CanFrame frame, int expected)
    {
        if (frame.Data.Length != expected)
        {
            throw new InvalidOperationException($"Unexpected payload length for command 0x{frame.Data[0]:X2}. Expected {expected}, got {frame.Data.Length}.");
        }
    }
}
