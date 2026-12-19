using PayLink.Application.Notifications;
using PayLink.Domain.Notifications;

namespace PayLink.Tests;

public class NotificationTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan[] Delays = [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];

    private static Notification New() => new(1, NotificationChannel.Sms, "Your payment was completed.", "PL-1", Now);

    // ---------- the notification itself ----------

    [Fact]
    public void NewNotification_IsPendingAndDueImmediately()
    {
        var notification = New();

        Assert.Equal(NotificationStatus.Pending, notification.Status);
        Assert.Equal(0, notification.Attempts);
        Assert.Equal(Now, notification.NextAttemptAt);
    }

    [Fact]
    public void SuccessfulDelivery_MarksItSent()
    {
        var notification = New();

        notification.MarkSent(Now);

        Assert.Equal(NotificationStatus.Sent, notification.Status);
        Assert.Equal(1, notification.Attempts);
        Assert.True(notification.NextAttemptAt is null);
    }

    [Fact]
    public void FailedDelivery_SchedulesARetryAfterTheFirstDelay()
    {
        var notification = New();

        notification.RecordFailure("provider down", Now, Delays);

        Assert.Equal(NotificationStatus.Pending, notification.Status);
        Assert.Equal(1, notification.Attempts);
        Assert.Equal(Now.AddSeconds(10), notification.NextAttemptAt);
        Assert.Equal("provider down", notification.LastError);
    }

    [Fact]
    public void RetriesUseTheNextDelayEachTime()
    {
        var notification = New();

        notification.RecordFailure("x", Now, Delays);
        notification.RecordFailure("x", Now, Delays);
        Assert.Equal(Now.AddSeconds(30), notification.NextAttemptAt);

        notification.RecordFailure("x", Now, Delays);
        Assert.Equal(Now.AddMinutes(2), notification.NextAttemptAt);
        Assert.Equal(NotificationStatus.Pending, notification.Status);
    }

    [Fact]
    public void AfterThreeRetriesTheNotificationIsMarkedUndelivered()
    {
        var notification = New();

        for (var i = 0; i < 4; i++) notification.RecordFailure("provider down", Now, Delays);

        Assert.Equal(NotificationStatus.Undelivered, notification.Status);
        Assert.Equal(4, notification.Attempts);
        Assert.True(notification.NextAttemptAt is null);
    }

    [Fact]
    public void ARetryThatSucceeds_EndsAsSent()
    {
        var notification = New();
        notification.RecordFailure("provider down", Now, Delays);

        notification.MarkSent(Now.AddSeconds(10));

        Assert.Equal(NotificationStatus.Sent, notification.Status);
        Assert.Equal(2, notification.Attempts);
        Assert.True(notification.LastError is null);
    }

    [Fact]
    public void FewerDelaysThanRetries_ReusesTheLastDelay()
    {
        var notification = New();

        for (var i = 0; i < 3; i++) notification.RecordFailure("x", Now, [TimeSpan.FromSeconds(5)]);

        Assert.Equal(Now.AddSeconds(5), notification.NextAttemptAt);
    }

    [Fact]
    public void ADeliveredOrUndeliveredNotification_CannotBeDeliveredAgain()
    {
        var sent = New();
        sent.MarkSent(Now);
        Assert.Throws<InvalidOperationException>(() => sent.MarkSent(Now));

        var undelivered = New();
        for (var i = 0; i < 4; i++) undelivered.RecordFailure("x", Now, Delays);
        Assert.Throws<InvalidOperationException>(() => undelivered.RecordFailure("x", Now, Delays));
    }

    // ---------- delivery service ----------

    [Fact]
    public async Task DeliveryService_SendsDueNotificationsAndMarksThemSent()
    {
        var store = new InMemoryNotificationStore();
        var clock = new MutableTimeProvider(new DateTimeOffset(Now));
        await store.AddAsync(New(), default);
        var sms = new ScriptedSender(NotificationChannel.Sms, () => false);

        var attempted = await new NotificationDeliveryService(store, [sms], new NotificationOptions(), clock).ProcessDueAsync();

        Assert.Equal(1, attempted);
        Assert.Equal(NotificationStatus.Sent, store.All[0].Status);
        Assert.Equal(1, sms.Calls);
    }

    [Fact]
    public async Task DeliveryService_WaitsForTheRetryTimeBeforeTryingAgain()
    {
        var store = new InMemoryNotificationStore();
        var clock = new MutableTimeProvider(new DateTimeOffset(Now));
        await store.AddAsync(New(), default);
        var sms = new ScriptedSender(NotificationChannel.Sms, () => true);
        var service = new NotificationDeliveryService(store, [sms], new NotificationOptions(), clock);

        await service.ProcessDueAsync();
        clock.Advance(TimeSpan.FromSeconds(5));
        var tooEarly = await service.ProcessDueAsync();
        clock.Advance(TimeSpan.FromSeconds(5));
        var onTime = await service.ProcessDueAsync();

        Assert.Equal(0, tooEarly);
        Assert.Equal(1, onTime);
        Assert.Equal(2, sms.Calls);
    }

    [Fact]
    public async Task DeliveryService_WithoutASenderForTheChannel_CountsItAsAFailure()
    {
        var store = new InMemoryNotificationStore();
        var clock = new MutableTimeProvider(new DateTimeOffset(Now));
        await store.AddAsync(New(), default);

        await new NotificationDeliveryService(store, [], new NotificationOptions(), clock).ProcessDueAsync();

        Assert.Equal(1, store.All[0].Attempts);
        Assert.Contains("No sender", store.All[0].LastError);
    }
}
