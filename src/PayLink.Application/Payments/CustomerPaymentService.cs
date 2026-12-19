using System.Text.RegularExpressions;
using PayLink.Application.Abstractions;
using PayLink.Application.Fees;
using PayLink.Domain.Billers;
using PayLink.Domain.Payments;

namespace PayLink.Application.Payments;

// The customer-facing side of Payment Processing: checks the request against the biller catalog,
// answers bill inquiries (FR-8) and starts payments (FR-9). The money workflow itself lives in PaymentService.
public sealed class CustomerPaymentService(
    IBillerCatalogRepository catalog,
    IBillerGatewayFactory gateways,
    IFeeCalculator fees,
    PaymentService payments,
    IPaymentRepository paymentRepository,
    PaymentOptions options)
{
    public async Task<InquiryResult> InquireAsync(
        long serviceId,
        IReadOnlyDictionary<string, string>? inputs,
        decimal? amount,
        CancellationToken cancellationToken = default)
    {
        var (biller, service, validInputs) = await ResolveAsync(serviceId, inputs, cancellationToken);

        decimal billAmount;
        if (service.InquiryMode == InquiryMode.Live)
        {
            var response = await InquireBillerAsync(biller.Code, service.Code, validInputs, cancellationToken);
            if (!response.Found)
                throw new KeyNotFoundException(response.Message ?? "The biller has no bill for these details.");
            billAmount = response.AmountDue;
        }
        else
        {
            // No live inquiry (TopUpNet, NetCo): PayLink quotes the fee locally for the amount the customer chose.
            billAmount = amount ?? throw new RequestValidationException("An amount is required for this service.");
            EnsureAmountInRange(service, billAmount);
        }

        var fee = fees.Calculate(biller.Code, billAmount);
        return new InquiryResult(serviceId, biller.Code, service.Code, billAmount, fee, billAmount + fee, service.Currency);
    }

    public async Task<PaymentResult> PayAsync(
        long customerUserId,
        long serviceId,
        string? idempotencyKey,
        decimal amount,
        IReadOnlyDictionary<string, string>? inputs,
        long? agentUserId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new RequestValidationException("An idempotency key is required (send it in the Idempotency-Key header).");
        if (idempotencyKey.Trim().Length > 100)
            throw new RequestValidationException("The idempotency key must not be longer than 100 characters.");

        var (biller, service, validInputs) = await ResolveAsync(serviceId, inputs, cancellationToken);

        return await payments.PayAsync(
            new PayBillCommand(customerUserId, biller.Code, service.Code, idempotencyKey, amount, validInputs,
                service.MinimumAmount, service.MaximumAmount, agentUserId),
            cancellationToken);
    }

    // Customer view when customerUserId is given (a payment of someone else is "not found"); support view when it is null.
    public async Task<PaymentDetails?> GetAsync(string reference, long? customerUserId, CancellationToken cancellationToken = default)
    {
        var payment = await paymentRepository.GetByReferenceAsync(reference, cancellationToken);
        if (payment is null || (customerUserId is not null && payment.CustomerUserId != customerUserId)) return null;

        return new PaymentDetails(
            ToSummary(payment),
            payment.History
                .OrderBy(change => change.ChangedAt)
                .Select(change => new PaymentHistoryItem(change.From, change.To, change.Reason, change.ChangedAt))
                .ToArray());
    }

    public async Task<IReadOnlyList<PaymentSummary>> ListAsync(long customerUserId, CancellationToken cancellationToken = default)
    {
        var list = await paymentRepository.ListByCustomerAsync(customerUserId, cancellationToken);
        return list.Select(ToSummary).ToArray();
    }

    private async Task<(Biller Biller, BillerServiceItem Service, IReadOnlyDictionary<string, string> Inputs)> ResolveAsync(
        long serviceId, IReadOnlyDictionary<string, string>? inputs, CancellationToken cancellationToken)
    {
        var service = await catalog.GetServiceByIdAsync(serviceId, cancellationToken)
            ?? throw new KeyNotFoundException("The service was not found.");
        var biller = await catalog.GetBillerByIdAsync(service.BillerId, cancellationToken)
            ?? throw new KeyNotFoundException("The biller was not found.");
        if (!service.IsActive || !biller.IsActive)
            throw new InvalidOperationException("This service is currently disabled.");

        var fields = await catalog.GetActiveInputFieldsAsync(serviceId, cancellationToken);
        return (biller, service, ValidateInputs(fields, inputs ?? new Dictionary<string, string>()));
    }

    // Only the fields defined in the catalog are accepted and forwarded to the biller.
    private static Dictionary<string, string> ValidateInputs(
        IReadOnlyList<ServiceInputField> fields, IReadOnlyDictionary<string, string> supplied)
    {
        var result = new Dictionary<string, string>();
        foreach (var field in fields.OrderBy(f => f.DisplayOrder))
        {
            supplied.TryGetValue(field.Name, out var raw);
            var value = raw?.Trim();

            if (string.IsNullOrEmpty(value))
            {
                if (field.IsRequired) throw new RequestValidationException($"'{field.Label}' is required.");
                continue;
            }

            if (field.MinLength is { } min && value.Length < min)
                throw new RequestValidationException($"'{field.Label}' must have at least {min} characters.");
            if (field.MaxLength is { } max && value.Length > max)
                throw new RequestValidationException($"'{field.Label}' must have at most {max} characters.");
            if (field.FieldType == InputFieldType.Number && !value.All(char.IsAsciiDigit))
                throw new RequestValidationException($"'{field.Label}' must contain digits only.");
            if (!string.IsNullOrEmpty(field.ValidationPattern) &&
                !Regex.IsMatch(value, field.ValidationPattern, RegexOptions.None, TimeSpan.FromMilliseconds(250)))
                throw new RequestValidationException($"'{field.Label}' has an invalid format.");

            result[field.Name] = value;
        }

        return result;
    }

    private static void EnsureAmountInRange(BillerServiceItem service, decimal amount)
    {
        if (amount < service.MinimumAmount || amount > service.MaximumAmount)
            throw new RequestValidationException(
                $"The amount must be between {service.MinimumAmount:0.00} and {service.MaximumAmount:0.00} EGP for {service.Name}.");
    }

    private async Task<BillerInquiryResponse> InquireBillerAsync(
        string billerCode, string serviceCode, IReadOnlyDictionary<string, string> inputs, CancellationToken cancellationToken)
    {
        var gateway = gateways.Get(billerCode);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.BillerTimeout);
        try
        {
            return await gateway.InquireAsync(new BillerInquiryRequest(serviceCode, inputs), timeout.Token)
                .WaitAsync(options.BillerTimeout, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new BillerUnavailableException($"{billerCode} is not answering right now. Please try again later.", ex);
        }
    }

    private static PaymentSummary ToSummary(Payment payment) => new(
        payment.Reference, payment.BillerCode, payment.ServiceCode, payment.BillAmount, payment.FeeAmount,
        payment.TotalAmount, payment.Status, payment.FailureReason, payment.CreatedAt);
}
