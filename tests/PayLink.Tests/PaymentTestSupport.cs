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
