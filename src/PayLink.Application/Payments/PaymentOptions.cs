namespace PayLink.Application.Payments;

// Business rules from section 2.6 of the brief. Defaults match the brief; bind from configuration so they can change without redeploying.
public sealed class PaymentOptions
{
    public decimal MinimumPayment { get; init; } = 5m;
    public decimal MaximumPayment { get; init; } = 10_000m;
    public TimeSpan BillerTimeout { get; init; } = TimeSpan.FromSeconds(10);

    // An agent earns 40% of PayLink's service fee on a payment made at the agent's terminal.
    public decimal AgentCommissionRate { get; init; } = 0.40m;
}
