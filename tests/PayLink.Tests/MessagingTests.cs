using PayLink.Application.Abstractions;
using PayLink.Application.Messaging;
using PayLink.Application.Notifications;
using PayLink.Domain.Messaging;
using PayLink.Domain.Notifications;
using PayLink.Domain.Payments;
using PayLink.Infrastructure.Messaging;

namespace PayLink.Tests;

internal sealed class InMemoryOutboxStore : IOutboxStore
{
    private readonly List<OutboxMessage> _all = [];
    public IReadOnlyList<OutboxMessage> All => _all;

    public Task AddAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        _all.Add(message);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OutboxMessage>> GetUnpublishedAsync(int maxCount, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OutboxMessage>>(_all.Where(m => m.PublishedAt is null).Take(maxCount).ToList());

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class RecordingPublisher : IMessagePublisher
{
    public List<(string RoutingKey, string Payload)> Published { get; } = [];

    // How many messages are accepted before the "broker" stops answering.
    public int AcceptBeforeFailing { get; set; } = int.MaxValue;

    public Task PublishAsync(string routingKey, string payload, CancellationToken cancellationToken)
    {
        if (Published.Count >= AcceptBeforeFailing) throw new MessageBusUnavailableException("The broker is down.");
        Published.Add((routingKey, payload));
        return Task.CompletedTask;
    }
}

// Events between the API and the worker service: the outbox, the relay and the consumers (notifications, reconciliation).
public class MessagingTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
    private static readonly FixedTimeProvider Clock = new(new DateTimeOffset(Now));

    private static Payment NewPayment(string key = "k1")
    {
        var payment = Payment.Create(7, 1, "ElectroCo", "ELECTRO-BILL", key, 100m, 2.50m);
        payment.MarkFundsHeld();
        payment.MarkSentToBiller();
        return payment;
    }

    private static Payment CompletedPayment()
    {
        var payment = NewPayment();
        payment.Complete();
        return payment;
    }

    private static Payment RefundedPayment()
    {
        var payment = NewPayment("k2");
        payment.Fail("The biller refused it.");
        payment.Refund();
        return payment;
    }

    // ---------- the outbox message ----------

    [Fact]
    public void NewOutboxMessage_IsNotPublishedYet()
    {
        var message = new OutboxMessage("payment.completed", "{}", Now);

        Assert.Null(message.PublishedAt);
        Assert.Equal(0, message.Attempts);
        Assert.Equal(Now, message.CreatedAt);
    }

    [Fact]
    public void OutboxMessage_RequiresARoutingKeyAndAPayload()
    {
        Assert.Throws<ArgumentException>(() => new OutboxMessage(" ", "{}", Now));
        Assert.Throws<ArgumentException>(() => new OutboxMessage("payment.completed", "", Now));
    }

    [Fact]
    public void MarkPublished_SetsTheTimeAndClearsTheLastError()
    {
        var message = new OutboxMessage("payment.completed", "{}", Now);
        message.RecordFailure("broker down");

        message.MarkPublished(Now.AddSeconds(1));

        Assert.Equal(Now.AddSeconds(1), message.PublishedAt);
        Assert.Equal(2, message.Attempts);
        Assert.Null(message.LastError);
    }

    [Fact]
    public void RecordFailure_KeepsTheErrorShort()
    {
        var message = new OutboxMessage("payment.completed", "{}", Now);

        message.RecordFailure(new string('x', 400));

        Assert.Equal(255, message.LastError!.Length);
        Assert.Null(message.PublishedAt);
    }

    // ---------- the observer that writes to the outbox ----------

    [Fact]
    public async Task ACompletedPayment_IsWrittenToTheOutbox()
    {
        var outbox = new InMemoryOutboxStore();
        var payment = CompletedPayment();

        await new PaymentEventObserver(outbox, Clock).OnPaymentChangedAsync(payment, CancellationToken.None);

        var message = Assert.Single(outbox.All);
        Assert.Equal(EventRoutingKeys.PaymentCompleted, message.RoutingKey);
        var body = EventJson.Deserialize<PaymentOutcomeEvent>(message.Payload);
        Assert.Equal(payment.Reference, body.Reference);
        Assert.Equal(7, body.CustomerUserId);
        Assert.Equal(100m, body.BillAmount);
    }

    [Fact]
    public async Task ARefundedPayment_IsWrittenToTheOutboxWithItsOwnRoutingKey()
    {
        var outbox = new InMemoryOutboxStore();

        await new PaymentEventObserver(outbox, Clock).OnPaymentChangedAsync(RefundedPayment(), CancellationToken.None);

        Assert.Equal(EventRoutingKeys.PaymentRefunded, Assert.Single(outbox.All).RoutingKey);
    }

    [Fact]
    public async Task PaymentsThatAreNotFinishedForTheCustomer_AreNotWrittenToTheOutbox()
    {
        var outbox = new InMemoryOutboxStore();
        var unknown = NewPayment("k3");
        unknown.MarkUnknown();
        var failed = NewPayment("k4");
        failed.Fail("refused");

        var observer = new PaymentEventObserver(outbox, Clock);
        await observer.OnPaymentChangedAsync(unknown, CancellationToken.None);
        await observer.OnPaymentChangedAsync(failed, CancellationToken.None);

        Assert.Empty(outbox.All);
    }

    // ---------- the relay: outbox -> broker ----------

    private static readonly string[] AllThree = ["{\"n\":1}", "{\"n\":2}", "{\"n\":3}"];

    private static async Task<InMemoryOutboxStore> OutboxWith(int count)
    {
        var outbox = new InMemoryOutboxStore();
        for (var i = 1; i <= count; i++)
            await outbox.AddAsync(new OutboxMessage("payment.completed", $"{{\"n\":{i}}}", Now), CancellationToken.None);
        return outbox;
    }

    [Fact]
    public async Task TheRelay_SendsEveryWaitingEventInOrderAndMarksThemPublished()
    {
        var outbox = await OutboxWith(3);
        var publisher = new RecordingPublisher();

        var sent = await new OutboxRelayService(outbox, publisher, Clock).PublishPendingAsync();

        Assert.Equal(3, sent);
        Assert.Equal(AllThree, publisher.Published.Select(p => p.Payload).ToArray());
        Assert.All(outbox.All, m => Assert.Equal(Now, m.PublishedAt));
    }

    [Fact]
    public async Task WhenTheBrokerIsDown_TheEventsStayInTheOutboxAndTheOrderIsKept()
    {
        var outbox = await OutboxWith(3);
        var publisher = new RecordingPublisher { AcceptBeforeFailing = 1 };
        var relay = new OutboxRelayService(outbox, publisher, Clock);

        var sent = await relay.PublishPendingAsync();

        Assert.Equal(1, sent);
        Assert.NotNull(outbox.All[0].PublishedAt);
        Assert.Null(outbox.All[1].PublishedAt);
        Assert.Equal(1, outbox.All[1].Attempts);
        Assert.Equal("The broker is down.", outbox.All[1].LastError);
        Assert.Equal(0, outbox.All[2].Attempts); // the relay stops at the first failure

        // The broker comes back: the rest goes out, still in order, and nothing is sent twice.
        publisher.AcceptBeforeFailing = int.MaxValue;
        Assert.Equal(2, await relay.PublishPendingAsync());
        Assert.Equal(AllThree, publisher.Published.Select(p => p.Payload).ToArray());
    }

    [Fact]
    public async Task AnEmptyOutbox_SendsNothing()
    {
        var sent = await new OutboxRelayService(new InMemoryOutboxStore(), new RecordingPublisher(), Clock).PublishPendingAsync();

        Assert.Equal(0, sent);
    }

    // ---------- consumer: payment outcome -> notifications (hard case 5 keeps working) ----------

    private sealed record Consumer(PaymentOutcomeHandler Handler, InMemoryNotificationStore Notifications, Payment Payment);

    private static async Task<Consumer> ConsumerFor(Payment payment)
    {
        var payments = new InMemoryPaymentRepository();
        await payments.AddIfAbsentAsync(payment, CancellationToken.None);
        var notifications = new InMemoryNotificationStore();
        var observer = new PaymentNotificationObserver(notifications, Clock);
        return new Consumer(new PaymentOutcomeHandler(payments, notifications, observer), notifications, payment);
    }

    private static string EventFor(Payment payment) => EventJson.Serialize(new PaymentOutcomeEvent(
        payment.Reference, payment.CustomerUserId, payment.Status.ToString(), payment.BillerCode, payment.BillAmount, payment.FeeAmount, Now));

    [Fact]
    public async Task APaymentOutcomeEvent_QueuesAnSmsAndAPushMessage()
    {
        var consumer = await ConsumerFor(CompletedPayment());

        await consumer.Handler.HandleAsync(EventFor(consumer.Payment));

        Assert.Equal(2, consumer.Notifications.All.Count);
        Assert.Contains(consumer.Notifications.All, n => n.Channel == NotificationChannel.Sms);
        Assert.Contains(consumer.Notifications.All, n => n.Channel == NotificationChannel.Push);
        Assert.All(consumer.Notifications.All, n => Assert.Equal(consumer.Payment.Reference, n.PaymentReference));
    }

    [Fact]
    public async Task TheSameEventTwice_QueuesTheMessagesOnlyOnce()
    {
        var consumer = await ConsumerFor(CompletedPayment());
        var message = EventFor(consumer.Payment);

        await consumer.Handler.HandleAsync(message);
        await consumer.Handler.HandleAsync(message); // the broker delivers at least once

        Assert.Equal(2, consumer.Notifications.All.Count);
    }

    [Fact]
    public async Task ARefundedPaymentEvent_QueuesTheFailureMessage()
    {
        var consumer = await ConsumerFor(RefundedPayment());

        await consumer.Handler.HandleAsync(EventFor(consumer.Payment));

        Assert.All(consumer.Notifications.All, n => Assert.Contains("failed", n.Message));
    }

    [Fact]
    public async Task AnEventForAnUnknownPayment_IsRejectedSoItGoesToTheDeadLetterQueue()
    {
        var consumer = await ConsumerFor(CompletedPayment());
        var other = EventJson.Serialize(new PaymentOutcomeEvent("PL-DOESNOTEXIST", 7, "Completed", "ElectroCo", 100m, 2.5m, Now));

        await Assert.ThrowsAsync<KeyNotFoundException>(() => consumer.Handler.HandleAsync(other));
        Assert.Empty(consumer.Notifications.All);
    }

    [Fact]
    public async Task AMessageThatIsNotJson_IsRejected()
    {
        var consumer = await ConsumerFor(CompletedPayment());

        await Assert.ThrowsAnyAsync<Exception>(() => consumer.Handler.HandleAsync("this is not json"));
    }

    // ---------- the event formats and the broker settings ----------

    [Fact]
    public void AReconciliationRequest_SurvivesTheTripThroughJson()
    {
        var request = new ReconciliationRequested("AquaCo", new DateOnly(2026, 12, 19), Now);

        var back = EventJson.Deserialize<ReconciliationRequested>(EventJson.Serialize(request));

        Assert.Equal(request, back);
    }

    [Fact]
    public void BrokerSettings_HaveLocalDefaultsAndCanBeOverridden()
    {
        var defaults = RabbitMqOptions.From(_ => null);
        Assert.Equal("localhost", defaults.HostName);
        Assert.Equal(5672, defaults.Port);
        Assert.Equal("paylink.events", defaults.Exchange);

        var settings = new Dictionary<string, string>
        {
            ["RabbitMq:HostName"] = "rabbitmq",
            ["RabbitMq:Port"] = "5673",
            ["RabbitMq:UserName"] = "u",
            ["RabbitMq:Password"] = "p"
        };
        var custom = RabbitMqOptions.From(key => settings.GetValueOrDefault(key));
        Assert.Equal("rabbitmq", custom.HostName);
        Assert.Equal(5673, custom.Port);
        Assert.Equal("u", custom.UserName);
    }
}
