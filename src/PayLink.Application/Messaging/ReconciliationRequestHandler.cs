using PayLink.Application.Reconciliation;

namespace PayLink.Application.Messaging;

// Consumer side of reconciliation: an administrator's request arrives from the broker and the comparison runs in the worker,
// so a slow settlement file never holds an API request.
public sealed class ReconciliationRequestHandler(ReconciliationService service)
{
    public async Task HandleAsync(string payload, CancellationToken cancellationToken = default)
    {
        var request = EventJson.Deserialize<ReconciliationRequested>(payload);
        await service.RunAsync(request.BillerCode, request.Date, cancellationToken);
    }
}
