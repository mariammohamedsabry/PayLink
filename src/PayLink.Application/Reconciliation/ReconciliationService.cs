using PayLink.Application.Abstractions;
using PayLink.Application.Payments;
using PayLink.Domain.Payments;
using PayLink.Domain.Reconciliation;

namespace PayLink.Application.Reconciliation;

// Compares PayLink's payments with a biller's settlement file for one day and reports every difference (FR-26).
// Unknown payments are resolved; every other difference is only flagged, support decides what to do with it.
public sealed class ReconciliationService(
    IPaymentRepository payments,
    BillerReportingSources sources,
    PaymentService paymentService,
    IReconciliationStore store,
    TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<ReconciliationRun> RunAsync(string billerCode, DateOnly date, CancellationToken cancellationToken = default)
    {
        var source = sources.Get(billerCode);

        var from = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var local = await payments.ListSentToBillerAsync(billerCode, from, from.AddDays(1), cancellationToken);

        IReadOnlyList<BillerPaymentRecord> settlement;
        try
        {
            settlement = await source.GetSettlementAsync(date, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new BillerUnavailableException($"{billerCode} did not deliver its settlement file.", ex);
        }

        var atBiller = settlement.GroupBy(r => r.Reference).ToDictionary(g => g.Key, g => g.First());
        var run = new ReconciliationRun(billerCode, from, _clock.GetUtcNow().UtcDateTime, local.Count);

        foreach (var payment in local)
        {
            atBiller.TryGetValue(payment.Reference, out var record);
            await CompareAsync(run, payment, record, cancellationToken);
        }

        var knownHere = local.Select(p => p.Reference).ToHashSet();
        foreach (var record in atBiller.Values.Where(r => !knownHere.Contains(r.Reference)))
        {
            run.AddDifference(DifferenceKind.PaidAtBillerUnknownToPayLink, record.Reference, null, null, record.Amount,
                DifferenceAction.FlaggedForSupport, "The biller lists a payment that PayLink has no record of.");
        }

        await store.AddAsync(run, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);
        return run;
    }

    private async Task CompareAsync(ReconciliationRun run, Payment payment, BillerPaymentRecord? record, CancellationToken cancellationToken)
    {
        var status = payment.Status.ToString();

        switch (payment.Status)
        {
            case PaymentStatus.Completed when record is null:
                run.AddDifference(DifferenceKind.MissingAtBiller, payment.Reference, status, payment.BillAmount, null,
                    DifferenceAction.FlaggedForSupport, "PayLink completed the payment but the biller's file does not list it.");
                break;

            case PaymentStatus.Completed when record!.Amount != payment.BillAmount:
                run.AddDifference(DifferenceKind.AmountMismatch, payment.Reference, status, payment.BillAmount, record.Amount,
                    DifferenceAction.FlaggedForSupport, "The amounts differ between PayLink and the biller.");
                break;

            // Hard case 7: the biller says it received a payment that PayLink has as failed. Only flagged, never changed.
            case PaymentStatus.Failed or PaymentStatus.Refunded when record is not null:
                run.AddDifference(DifferenceKind.FailedHereButPaidAtBiller, payment.Reference, status, payment.BillAmount, record.Amount,
                    DifferenceAction.FlaggedForSupport, "PayLink has this payment as failed but the biller received it. Support must review.");
                break;

            case PaymentStatus.Unknown or PaymentStatus.SentToBiller when record is not null:
                if (await paymentService.HandleBillerCallbackAsync(payment.Reference, true,
                        "Reconciliation: the biller's file lists the payment.", cancellationToken) == CallbackOutcome.Applied)
                    run.AddDifference(DifferenceKind.UnknownConfirmedByBiller, payment.Reference, status, payment.BillAmount, record.Amount,
                        DifferenceAction.PaymentCompleted, "The biller's file lists the payment, so it was completed.");
                break;

            // Only an Unknown payment is failed when the file does not list it. One that is still SentToBiller may be in flight.
            case PaymentStatus.Unknown when record is null:
                if (await paymentService.HandleBillerCallbackAsync(payment.Reference, false,
                        "Reconciliation found no payment at the biller.", cancellationToken) == CallbackOutcome.Applied)
                    run.AddDifference(DifferenceKind.UnknownNotFoundAtBiller, payment.Reference, status, payment.BillAmount, null,
                        DifferenceAction.PaymentFailedAndRefunded, "The biller's file does not list the payment, so it was failed and the money returned.");
                break;
        }
    }
}

public sealed record DifferenceView(
    long DifferenceId, string Kind, string Reference, string? LocalStatus, decimal? LocalAmount, decimal? BillerAmount,
    string Action, string Note, string ReviewStatus);

public sealed record ReconciliationRunView(
    long RunId, string BillerCode, DateTime ReportDate, DateTime RunAt, int CheckedCount, int DifferenceCount,
    IReadOnlyList<DifferenceView> Differences);

public sealed class ReconciliationQueryService(IReconciliationStore store)
{
    public async Task<ReconciliationRunView?> GetAsync(long runId, CancellationToken cancellationToken = default)
    {
        var run = await store.GetAsync(runId, cancellationToken);
        return run is null ? null : ToView(run);
    }

    public async Task<IReadOnlyList<ReconciliationRunView>> ListAsync(CancellationToken cancellationToken = default) =>
        (await store.ListAsync(50, cancellationToken)).Select(ToView).ToArray();

    public static ReconciliationRunView ToView(ReconciliationRun run) => new(
        run.RunId, run.BillerCode, run.ReportDate, run.RunAt, run.CheckedCount, run.Differences.Count,
        run.Differences
            .Select(d => new DifferenceView(d.DifferenceId, d.Kind.ToString(), d.Reference, d.LocalStatus, d.LocalAmount,
                d.BillerAmount, d.Action.ToString(), d.Note, d.ReviewStatus.ToString()))
            .ToArray());
}
