using System.Threading.Channels;

namespace MyGamingMap.API.Services.EraSummaries;

public sealed record EraSummaryWorkItem(
    Guid JobId,
    string MapHash,
    IReadOnlyList<EraFacts> Facts);

/// <summary>
/// Bounded in-memory queue for summary-generation requests. The durable claim
/// and result live in PostgreSQL; this queue only dispatches work to a worker
/// in the current API process.
/// </summary>
public sealed class EraSummaryWorkQueue
{
    private readonly Channel<EraSummaryWorkItem> _channel =
        Channel.CreateBounded<EraSummaryWorkItem>(new BoundedChannelOptions(100)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
        });

    public bool TryEnqueue(EraSummaryWorkItem workItem) =>
        _channel.Writer.TryWrite(workItem);

    public IAsyncEnumerable<EraSummaryWorkItem> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}
