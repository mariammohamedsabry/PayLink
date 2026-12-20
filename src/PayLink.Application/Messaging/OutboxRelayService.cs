using PayLink.Application.Abstractions;

namespace PayLink.Application.Messaging;

// Sends the events waiting in the outbox to the broker. A background worker calls PublishPendingAsync every second.
// At-least-once: if the process stops after a send and before the save, the event is sent again; consumers ignore duplicates.
public sealed class OutboxRelayService(IOutboxStore store, IMessagePublisher publisher, TimeProvider? clock = null)
{
    private const int BatchSize = 50;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    // Returns how many events were sent in this pass.
    public async Task<int> PublishPendingAsync(CancellationToken cancellationToken = default)
    {
        var pending = await store.GetUnpublishedAsync(BatchSize, cancellationToken);
        var published = 0;

        try
        {
            foreach (var message in pending)
            {
                try
                {
                    await publisher.PublishAsync(message.RoutingKey, message.Payload, cancellationToken);
                    message.MarkPublished(_clock.GetUtcNow().UtcDateTime);
                    published++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // The broker is not answering: keep the order, stop here and try again in the next pass.
                    message.RecordFailure(ex.Message);
                    break;
                }
            }
        }
        finally
        {
            // Also when the application is stopping: what was already sent must not be sent again if we can avoid it.
            await store.SaveChangesAsync(CancellationToken.None);
        }

        return published;
    }
}
