namespace PayLink.Application.Notifications;

public sealed class NotificationOptions
{
    // Waiting time before retry 1, 2 and 3 of a failed delivery (the last value is reused if there are fewer).
    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } =
        [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);
}
