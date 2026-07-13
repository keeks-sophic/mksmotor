namespace MksCanControl;

public enum CanTraceKind
{
    Info,
    ControlTx,
    ControlRx,
    FrameTx,
    FrameRx,
    TextRx
}

public sealed record CanTraceEntry(DateTime TimestampUtc, CanTraceKind Kind, string Message, CanFrame? Frame = null);
