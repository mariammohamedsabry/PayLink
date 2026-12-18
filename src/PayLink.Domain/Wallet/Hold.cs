namespace PayLink.Domain.Wallet;

public class Hold
{
    private Hold() { } // For Entity Framework Core.

    public Hold(long walletId, long paymentId, decimal amount)
    {
        if (walletId <= 0) throw new ArgumentOutOfRangeException(nameof(walletId));
        if (paymentId <= 0) throw new ArgumentOutOfRangeException(nameof(paymentId));
        if (amount <= 0 || decimal.Round(amount, 2, MidpointRounding.AwayFromZero) != amount)
            throw new ArgumentOutOfRangeException(nameof(amount));
        WalletId = walletId;
        PaymentId = paymentId;
        Amount = amount;
        Status = HoldStatus.Active;
        CreatedAt = DateTime.UtcNow;
    }

    public long HoldId { get; private set; }
    public long WalletId { get; private set; }
    public long PaymentId { get; private set; }
    public decimal Amount { get; private set; }
    public HoldStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? ReleasedAt { get; private set; }

    public void Finalise()
    {
        EnsureActive();
        Status = HoldStatus.Finalised;
    }

    public void Release()
    {
        EnsureActive();
        Status = HoldStatus.Released;
        ReleasedAt = DateTime.UtcNow;
    }

    private void EnsureActive()
    {
        if (Status != HoldStatus.Active) throw new InvalidOperationException("Only an active hold can be finalised or released.");
    }
}
