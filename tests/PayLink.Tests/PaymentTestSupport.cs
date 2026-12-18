using PayLink.Application.Abstractions;
using PayLink.Application.Payments;
using PayLink.Domain.Payments;
using PayLink.Domain.Wallet;

namespace PayLink.Tests;

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

internal sealed class ScriptedBillerGateway(
    string billerCode,
    Func<BillerPaymentRequest, CancellationToken, Task<BillerPaymentResponse>> script) : IBillerGateway
{
    private int _calls;
    public string BillerCode => billerCode;
    public int Calls => _calls;

    public Task<BillerPaymentResponse> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        return script(request, cancellationToken);
    }

    public static ScriptedBillerGateway Always(string code, BillerOutcome outcome, string? message = null) =>
        new(code, (_, _) => Task.FromResult(new BillerPaymentResponse(outcome, outcome == BillerOutcome.Refused ? "E1" : null, message)));
}

internal sealed class InMemoryPaymentRepository : IPaymentRepository
{
    private readonly object _gate = new();
    private readonly List<Payment> _payments = [];
    private long _nextId = 1;

    public IReadOnlyList<Payment> All { get { lock (_gate) return _payments.ToList(); } }

    public Task<(Payment Payment, bool Created)> AddIfAbsentAsync(Payment payment, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var existing = _payments.FirstOrDefault(p =>
                p.CustomerUserId == payment.CustomerUserId && p.IdempotencyKey == payment.IdempotencyKey);
            if (existing is not null) return Task.FromResult((existing, false));

            typeof(Payment).GetProperty(nameof(Payment.PaymentId))!.SetValue(payment, _nextId++);
            _payments.Add(payment);
            return Task.FromResult((payment, true));
        }
    }

    public Task<Payment?> GetByReferenceAsync(string reference, CancellationToken cancellationToken)
    {
        lock (_gate) return Task.FromResult(_payments.FirstOrDefault(p => p.Reference == reference));
    }

    public Task SaveAsync(Payment payment, CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class InMemoryPaymentLedger : IPaymentLedger
{
    private readonly object _gate = new();
    private readonly List<LedgerEntry> _entries = [];
    private readonly Dictionary<long, Hold> _holds = [];
    private readonly Dictionary<long, long> _walletByUser = [];

    public void CreateWallet(long userId, long walletId, decimal openingBalance)
    {
        lock (_gate)
        {
            _walletByUser[userId] = walletId;
            _entries.AddRange(JournalTransaction.CreateTopUp(walletId, openingBalance).Entries);
        }
    }

    public decimal Available(long walletId) => Net(walletId, AccountCategory.CustomerWalletLiability);
    public decimal Held(long walletId) => Net(walletId, AccountCategory.HeldFunds);
    public decimal BillerPayable() => Net(null, AccountCategory.BillerPayableClearing);
    public decimal FeeRevenue() => Net(null, AccountCategory.PayLinkFeeRevenue);

    public Task<long?> GetWalletIdAsync(long customerUserId, CancellationToken cancellationToken)
    {
        lock (_gate) return Task.FromResult(_walletByUser.TryGetValue(customerUserId, out var id) ? (long?)id : null);
    }

    public Task<bool> TryHoldFundsAsync(long walletId, long paymentId, decimal amount, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Net(walletId, AccountCategory.CustomerWalletLiability) < amount) return Task.FromResult(false);
            _holds[paymentId] = new Hold(walletId, paymentId, amount);
            _entries.AddRange(JournalTransaction.CreateHold(walletId, amount, $"Hold for payment {paymentId}").Entries);
            return Task.FromResult(true);
        }
    }

    public Task FinaliseHoldAsync(long paymentId, decimal billAmount, decimal feeAmount, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var hold = _holds[paymentId];
            hold.Finalise();
            _entries.AddRange(JournalTransaction.CreatePaymentCompletion(hold.WalletId, billAmount, feeAmount, $"Payment {paymentId} completed").Entries);
            return Task.CompletedTask;
        }
    }

    public Task ReleaseHoldAsync(long paymentId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var hold = _holds[paymentId];
            hold.Release();
            _entries.AddRange(JournalTransaction.CreateHoldRelease(hold.WalletId, hold.Amount, $"Payment {paymentId} released").Entries);
            return Task.CompletedTask;
        }
    }

    private decimal Net(long? walletId, AccountCategory category)
    {
        lock (_gate)
        {
            return _entries.Where(e => e.WalletId == walletId && e.AccountCategory == category)
                .Sum(e => e.Direction == LedgerDirection.Credit ? e.Amount : -e.Amount);
        }
    }
}
