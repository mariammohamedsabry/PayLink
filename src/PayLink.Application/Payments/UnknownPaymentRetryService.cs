using PayLink.Application.Abstractions;

namespace PayLink.Application.Payments;

// Command-style retries (section 2.6): an Unknown payment is asked about again after 1, 5 and 15 minutes.
// If the biller knows the payment it is completed; after the third check it waits for reconciliation.
public sealed class UnknownPaymentRetryService(
    IPaymentRepository payments,
    BillerReportingSources sources,
    PaymentService paymentService,
    PaymentOptions options,
    TimeProvider? clock = null)
{
    private const int BatchSize = 50;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    // Returns how many payments were checked in this pass.
    public async Task<int> ProcessDueAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var due = await payments.GetDueStatusChecksAsync(now, BatchSize, cancellationToken);

        foreach (var payment in due)
        {
            BillerPaymentRecord? atBiller = null;
            try
            {
                atBiller = await sources.Get(payment.BillerCode).FindPaymentAsync(payment.Reference, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // The biller did not answer: this check counts, the next one is planned below.
            }

            if (atBiller is not null)
            {
                await paymentService.HandleBillerCallbackAsync(
                    payment.Reference, success: true, reason: "The biller confirmed the payment when asked again.", cancellationToken);
            }
            else
            {
                payment.RecordStatusCheck(options.UnknownRetryOffsets);
                await payments.SaveAsync(payment, cancellationToken);
            }
        }

        return due.Count;
    }
}
