using PayLink.Application.Fees;
using PayLink.Application.Fraud;
using PayLink.Application.Payments;

namespace PayLink.Application.Settings;

// Builds the business-rule objects from a key lookup (configuration plus database overrides), so a new value is used
// by the next request. TDD red step: only a skeleton so the tests compile.
public static class RuntimeSettings
{
    public static PaymentOptions BuildPaymentOptions(Func<string, string?> get) =>
        throw new NotImplementedException("TDD red step.");

    public static FraudOptions BuildFraudOptions(Func<string, string?> get) =>
        throw new NotImplementedException("TDD red step.");

    public static IFeeCalculator BuildFeeCalculator(Func<string, string?> get, TimeProvider? clock = null) =>
        throw new NotImplementedException("TDD red step.");
}
