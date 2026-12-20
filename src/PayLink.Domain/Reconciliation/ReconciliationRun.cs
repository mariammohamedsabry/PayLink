namespace PayLink.Domain.Reconciliation;

public enum DifferenceKind
{
    FailedHereButPaidAtBiller,   // our payment is Failed or Refunded, the biller says it received it (hard case 7)
    MissingAtBiller,             // our payment is Completed, the biller's file does not list it
    AmountMismatch,              // both sides know the payment but the amounts differ
    PaidAtBillerUnknownToPayLink,// the biller lists a payment we have no record of
    UnknownConfirmedByBiller,    // an Unknown (or still waiting) payment turned out to be paid
    UnknownNotFoundAtBiller      // an Unknown payment is not in the biller's file
}

public enum DifferenceAction
{
    FlaggedForSupport,           // nothing was changed, support has to look at it
    PaymentCompleted,            // reconciliation completed the payment
    PaymentFailedAndRefunded     // reconciliation failed the payment and returned the money
}

public enum ReviewStatus { Open, Reviewed }

// One comparison of PayLink's payments with a biller's settlement file for one day (FR-26).
public class ReconciliationRun
{
    private readonly List<ReconciliationDifference> _differences = [];

    private ReconciliationRun() { } // For Entity Framework Core.

    public ReconciliationRun(string billerCode, DateTime reportDate, DateTime runAt, int checkedCount)
    {
        if (string.IsNullOrWhiteSpace(billerCode)) throw new ArgumentException("Biller code is required.", nameof(billerCode));
        if (checkedCount < 0) throw new ArgumentOutOfRangeException(nameof(checkedCount));

        BillerCode = billerCode.Trim();
        ReportDate = reportDate.Date;
        RunAt = runAt;
        CheckedCount = checkedCount;
    }

    public long RunId { get; private set; }
    public string BillerCode { get; private set; } = null!;
    public DateTime ReportDate { get; private set; }
    public DateTime RunAt { get; private set; }
    public int CheckedCount { get; private set; }
    public IReadOnlyCollection<ReconciliationDifference> Differences => _differences.AsReadOnly();

    public void AddDifference(DifferenceKind kind, string reference, string? localStatus, decimal? localAmount,
        decimal? billerAmount, DifferenceAction action, string note) =>
        _differences.Add(new ReconciliationDifference(kind, reference, localStatus, localAmount, billerAmount, action, note));
}

public class ReconciliationDifference
{
    private ReconciliationDifference() { } // For Entity Framework Core.

    internal ReconciliationDifference(DifferenceKind kind, string reference, string? localStatus, decimal? localAmount,
        decimal? billerAmount, DifferenceAction action, string note)
    {
        Kind = kind;
        Reference = reference;
        LocalStatus = localStatus;
        LocalAmount = localAmount;
        BillerAmount = billerAmount;
        Action = action;
        Note = note.Length > 255 ? note[..255] : note;
        ReviewStatus = action == DifferenceAction.FlaggedForSupport ? ReviewStatus.Open : ReviewStatus.Reviewed;
    }

    public long DifferenceId { get; private set; }
    public long RunId { get; private set; }
    public DifferenceKind Kind { get; private set; }
    public string Reference { get; private set; } = null!;
    public string? LocalStatus { get; private set; }
    public decimal? LocalAmount { get; private set; }
    public decimal? BillerAmount { get; private set; }
    public DifferenceAction Action { get; private set; }
    public string Note { get; private set; } = null!;
    public ReviewStatus ReviewStatus { get; private set; }
}
