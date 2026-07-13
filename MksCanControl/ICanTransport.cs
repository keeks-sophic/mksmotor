namespace MksCanControl;

public interface ICanTransport : IAsyncDisposable
{
    event EventHandler<CanTraceEntry>? TraceReceived;
    Task OpenAsync(CancellationToken cancellationToken);
    Task SendAsync(CanFrame frame, CancellationToken cancellationToken);
    Task<CanFrame?> ReceiveAsync(Func<CanFrame, bool> predicate, TimeSpan timeout, CancellationToken cancellationToken);
}
