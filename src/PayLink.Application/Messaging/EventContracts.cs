using System.Text.Json;

namespace PayLink.Application.Messaging;

// Routing keys of the events that travel between the API and the worker service (topic exchange "paylink.events").
public static class EventRoutingKeys
{
    public const string PaymentCompleted = "payment.completed";
    public const string PaymentRefunded = "payment.refunded";
    public const string ReconciliationRequested = "reconciliation.requested";
    public const string ProviderOutageRequested = "simulation.provider-outage";
}

// A payment reached a final outcome for the customer. Consumers load the payment by Reference, so the event stays small.
public sealed record PaymentOutcomeEvent(
    string Reference, long CustomerUserId, string Status, string BillerCode, decimal BillAmount, decimal FeeAmount, DateTime OccurredAtUtc);

// An administrator asked for the reconciliation of one biller and one day (FR-26).
public sealed record ReconciliationRequested(string BillerCode, DateOnly Date, DateTime RequestedAtUtc);

// For the demo and tests (hard case 5): switch a simulated notification provider down or up.
public sealed record ProviderOutageRequested(string Channel, bool Down);

public sealed class MessageBusUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

// One place that turns events into JSON and back, so producers and consumers always agree on the format.
public static class EventJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize<T>(T message) => JsonSerializer.Serialize(message, Options);

    public static T Deserialize<T>(string payload) where T : class =>
        JsonSerializer.Deserialize<T>(payload, Options)
        ?? throw new InvalidOperationException($"The message is not a valid {typeof(T).Name}.");
}
