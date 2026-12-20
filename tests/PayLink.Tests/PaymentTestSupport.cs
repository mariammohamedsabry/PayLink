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
    Func<BillerPaymentRequest, CancellationToken, Task<BillerPaymentResponse>> script) : IBillerGateway, IBillerReporting
{
    // What the biller says it received (its settlement file) and whether asking it fails.
    public List<BillerPaymentRecord> Records { get; } = [];
    public bool ReportingFails { get; set; }

    public Task<BillerPaymentRecord?> FindPaymentAsync(string reference, CancellationToken cancellationToken)
    {
        if (ReportingFails) throw new HttpRequestException("The biller is not answering.");
        return Task.FromResult(Records.FirstOrDefault(r => r.Reference == reference));
    }

    public Task<IReadOnlyList<BillerPaymentRecord>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken)
    {
        if (ReportingFails) throw new HttpRequestException("The biller is not answering.");
        return Task.FromResult<IReadOnlyList<BillerPaymentRecord>>(
            Records.Where(r => DateOnly.FromDateTime(r.AtUtc) == date).ToList());
    }

    private int _calls;
    public string BillerCode => billerCode;
    public int Calls => _calls;
    public BillerInquiryResponse InquiryAnswer { get; set; } = new(true, 236m);

    public Task<BillerInquiryResponse> InquireAsync(BillerInquiryRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(InquiryAnswer);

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

    public Task<IReadOnlyList<Payment>> GetDueStatusChecksAsync(DateTime nowUtc, int maxCount, CancellationToken cancellationToken)
    {
        lock (_gate)
            return Task.FromResult<IReadOnlyList<Payment>>(
                _payments.Where(p => p.Status == PaymentStatus.Unknown && p.NextStatusCheckAt <= nowUtc).Take(maxCount).ToList());
    }

    public Task<IReadOnlyList<Payment>> ListSentToBillerAsync(string billerCode, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken)
    {
        PaymentStatus[] sent = [PaymentStatus.SentToBiller, PaymentStatus.Completed, PaymentStatus.Failed, PaymentStatus.Refunded, PaymentStatus.Unknown];
        lock (_gate)
            return Task.FromResult<IReadOnlyList<Payment>>(_payments
                .Where(p => p.BillerCode == billerCode && p.CreatedAt >= fromUtc && p.CreatedAt < toUtc && sent.Contains(p.Status)).ToList());
    }

    public Task<IReadOnlyList<Payment>> ListByCustomerAsync(long customerUserId, CancellationToken cancellationToken)
    {
        lock (_gate)
            return Task.FromResult<IReadOnlyList<Payment>>(
                _payments.Where(p => p.CustomerUserId == customerUserId).OrderByDescending(p => p.PaymentId).ToList());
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

    public Task FinaliseHoldAsync(long paymentId, decimal billAmount, decimal feeAmount,
        long? agentWalletId, decimal commissionAmount, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var hold = _holds[paymentId];
            hold.Finalise();
            _entries.AddRange(JournalTransaction.CreatePaymentCompletion(hold.WalletId, billAmount, feeAmount, $"Payment {paymentId} completed").Entries);
            if (agentWalletId is not null && commissionAmount > 0)
                _entries.AddRange(JournalTransaction.CreateAgentCommission(agentWalletId.Value, commissionAmount, $"Commission for payment {paymentId}").Entries);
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

internal sealed class FakeCatalog : PayLink.Application.Abstractions.IBillerCatalogRepository
{
    private readonly List<PayLink.Domain.Billers.Biller> _billers = [];
    private readonly List<PayLink.Domain.Billers.BillerServiceItem> _services = [];
    private readonly List<PayLink.Domain.Billers.ServiceInputField> _fields = [];

    private static void SetId(object entity, string property, long id) =>
        entity.GetType().GetProperty(property)!.SetValue(entity, id);

    public PayLink.Domain.Billers.Biller AddBiller(long id, string code, bool active = true)
    {
        var biller = new PayLink.Domain.Billers.Biller(code, code);
        SetId(biller, "BillerId", id);
        biller.SetActive(active);
        _billers.Add(biller);
        return biller;
    }

    public PayLink.Domain.Billers.BillerServiceItem AddService(
        long id, long billerId, string code, PayLink.Domain.Billers.InquiryMode mode, decimal min = 5m, decimal max = 10_000m, bool active = true)
    {
        var service = new PayLink.Domain.Billers.BillerServiceItem(billerId, code, code, min, max, mode);
        SetId(service, "BillerServiceId", id);
        service.SetActive(active);
        _services.Add(service);
        return service;
    }

    public void AddField(long serviceId, string name, bool required = true, int? min = null, int? max = null, string? pattern = null,
        PayLink.Domain.Billers.InputFieldType type = PayLink.Domain.Billers.InputFieldType.Text) =>
        _fields.Add(new PayLink.Domain.Billers.ServiceInputField(serviceId, name, name, type, required, 0, min, max, pattern));

    public Task<PayLink.Domain.Billers.BillerServiceItem?> GetServiceByIdAsync(long serviceId, CancellationToken ct) =>
        Task.FromResult(_services.FirstOrDefault(s => s.BillerServiceId == serviceId));

    public Task<PayLink.Domain.Billers.Biller?> GetBillerByIdAsync(long billerId, CancellationToken ct) =>
        Task.FromResult(_billers.FirstOrDefault(b => b.BillerId == billerId));

    public Task<IReadOnlyList<PayLink.Domain.Billers.ServiceInputField>> GetActiveInputFieldsAsync(long serviceId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PayLink.Domain.Billers.ServiceInputField>>(_fields.Where(f => f.BillerServiceId == serviceId).ToList());

    public Task<IReadOnlyList<PayLink.Domain.Billers.Biller>> GetActiveBillersAsync(CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<PayLink.Domain.Billers.BillerServiceItem>> GetActiveServicesAsync(long billerId, CancellationToken ct) => throw new NotSupportedException();
    public Task<bool> BillerCodeExistsAsync(string code, long? exceptBillerId, CancellationToken ct) => throw new NotSupportedException();
    public Task<bool> ServiceCodeExistsAsync(long billerId, string code, long? exceptServiceId, CancellationToken ct) => throw new NotSupportedException();
    public Task AddBillerAsync(PayLink.Domain.Billers.Biller biller, CancellationToken ct) => throw new NotSupportedException();
    public Task AddServiceAsync(PayLink.Domain.Billers.BillerServiceItem service, IReadOnlyList<PayLink.Application.BillerCatalog.InputFieldWriteRequest> inputFields, CancellationToken ct) => throw new NotSupportedException();
    public Task ReplaceServiceInputFieldsAsync(long serviceId, IReadOnlyList<PayLink.Application.BillerCatalog.InputFieldWriteRequest> inputFields, CancellationToken ct) => throw new NotSupportedException();
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}

internal sealed class FakeFraudDataSource : PayLink.Application.Abstractions.IFraudDataSource
{
    public PayLink.Application.Abstractions.CustomerRiskProfile? Profile { get; set; } =
        new(PayLink.Domain.Accounts.AccountStatus.Active, null, 5000m);
    public decimal CommittedToday { get; set; }
    public int RecentCount { get; set; }
    public int CountCalls { get; private set; }
    public List<(long UserId, DateTime Until)> Blocks { get; } = [];

    public Task<PayLink.Application.Abstractions.CustomerRiskProfile?> GetRiskProfileAsync(long customerUserId, CancellationToken ct) =>
        Task.FromResult(Profile);

    public Task<decimal> GetCommittedTotalSinceAsync(long customerUserId, DateTime sinceUtc, CancellationToken ct) =>
        Task.FromResult(CommittedToday);

    public Task<int> CountPaymentsSinceAsync(long customerUserId, DateTime sinceUtc, CancellationToken ct)
    {
        CountCalls++;
        return Task.FromResult(RecentCount);
    }

    public Task BlockUntilAsync(long customerUserId, DateTime untilUtc, CancellationToken ct)
    {
        Blocks.Add((customerUserId, untilUtc));
        return Task.CompletedTask;
    }
}

internal sealed class ScriptedFraudCheck(PayLink.Application.Fraud.FraudDecision decision) : PayLink.Application.Fraud.IFraudCheck
{
    public static ScriptedFraudCheck AllowAll => new(PayLink.Application.Fraud.FraudDecision.Allow);

    public Task<PayLink.Application.Fraud.FraudDecision> CheckAsync(long customerUserId, decimal amount, CancellationToken ct) =>
        Task.FromResult(decision);
}

internal sealed class FakeAgentDirectory(InMemoryPaymentLedger ledger, params long[] agentUserIds) : PayLink.Application.Abstractions.IAgentDirectory
{
    public async Task<long?> GetAgentWalletIdAsync(long agentUserId, CancellationToken ct) =>
        agentUserIds.Contains(agentUserId) ? await ledger.GetWalletIdAsync(agentUserId, ct) : null;
}

internal sealed class InMemoryNotificationStore : PayLink.Application.Abstractions.INotificationStore
{
    private readonly List<PayLink.Domain.Notifications.Notification> _all = [];
    public IReadOnlyList<PayLink.Domain.Notifications.Notification> All => _all;

    public Task AddAsync(PayLink.Domain.Notifications.Notification notification, CancellationToken ct)
    {
        _all.Add(notification);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PayLink.Domain.Notifications.Notification>> GetDueAsync(DateTime nowUtc, int maxCount, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PayLink.Domain.Notifications.Notification>>(_all
            .Where(n => n.Status == PayLink.Domain.Notifications.NotificationStatus.Pending && n.NextAttemptAt <= nowUtc)
            .Take(maxCount).ToList());

    public Task<IReadOnlyList<PayLink.Domain.Notifications.Notification>> ListForUserAsync(long userId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PayLink.Domain.Notifications.Notification>>(_all.Where(n => n.UserId == userId).ToList());

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class ScriptedSender(PayLink.Domain.Notifications.NotificationChannel channel, Func<bool> fails) : PayLink.Application.Abstractions.INotificationSender
{
    public PayLink.Domain.Notifications.NotificationChannel Channel => channel;
    public int Calls { get; private set; }

    public Task SendAsync(long userId, string message, CancellationToken ct)
    {
        Calls++;
        return fails() ? Task.FromException(new InvalidOperationException("The provider is down.")) : Task.CompletedTask;
    }
}

internal sealed class ThrowingObserver : PayLink.Application.Abstractions.IPaymentObserver
{
    public Task OnPaymentChangedAsync(PayLink.Domain.Payments.Payment payment, CancellationToken ct) =>
        throw new InvalidOperationException("The observer is broken.");
}

internal sealed class FakeProfileRepository(params PayLink.Domain.Accounts.CustomerProfile[] profiles) : PayLink.Application.Abstractions.ICustomerProfileRepository
{
    public int Saves { get; private set; }

    public Task<PayLink.Domain.Accounts.CustomerProfile?> GetAsync(long userId, CancellationToken ct) =>
        Task.FromResult(profiles.FirstOrDefault(p => p.UserId == userId));

    public Task SaveChangesAsync(CancellationToken ct)
    {
        Saves++;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryReconciliationStore : PayLink.Application.Abstractions.IReconciliationStore
{
    private readonly List<PayLink.Domain.Reconciliation.ReconciliationRun> _runs = [];
    public IReadOnlyList<PayLink.Domain.Reconciliation.ReconciliationRun> All => _runs;

    public Task AddAsync(PayLink.Domain.Reconciliation.ReconciliationRun run, CancellationToken ct)
    {
        _runs.Add(run);
        return Task.CompletedTask;
    }

    public Task<PayLink.Domain.Reconciliation.ReconciliationRun?> GetAsync(long runId, CancellationToken ct) =>
        Task.FromResult(_runs.FirstOrDefault(r => r.RunId == runId));

    public Task<IReadOnlyList<PayLink.Domain.Reconciliation.ReconciliationRun>> ListAsync(int maxCount, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PayLink.Domain.Reconciliation.ReconciliationRun>>(_runs.Take(maxCount).ToList());

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}
