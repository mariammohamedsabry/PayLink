using System.Collections.Concurrent;

namespace PayLink.MockBillers;

// Behaviour switches for the three mock billers. Tests and the demo change them through /admin/{biller}/mode.
public sealed record BillerBehaviour(string Mode, TimeSpan Delay);

public sealed record SettlementRecord(string Biller, string Reference, decimal Amount, DateTime AtUtc);

public sealed class MockState
{
    public static readonly string[] Billers = ["electroco", "aquaco", "topupnet"];
    public static readonly string[] Modes = ["normal", "slow", "refuse", "down", "fail-callback", "duplicate-callback"];

    private static readonly Dictionary<string, TimeSpan> DefaultDelays = new()
    {
        ["electroco"] = TimeSpan.Zero,          // fast, under 1 second
        ["aquaco"] = TimeSpan.FromSeconds(2),   // slower, 2 to 4 seconds
        ["topupnet"] = TimeSpan.FromSeconds(3)  // delay before the callback
    };

    private readonly ConcurrentDictionary<string, BillerBehaviour> _behaviours = new();
    private readonly ConcurrentQueue<SettlementRecord> _received = new();

    public BillerBehaviour Get(string biller) =>
        _behaviours.GetOrAdd(biller, b => new BillerBehaviour("normal", DefaultDelays[b]));

    public void Set(string biller, string mode, TimeSpan? delay)
    {
        var effective = delay ?? (mode == "slow" ? TimeSpan.FromSeconds(12) : DefaultDelays[biller]);
        _behaviours[biller] = new BillerBehaviour(mode, effective);
    }

    public void Reset()
    {
        _behaviours.Clear();
        _received.Clear();
    }

    public void RecordPayment(string biller, string reference, decimal amount) =>
        _received.Enqueue(new SettlementRecord(biller, reference, amount, DateTime.UtcNow));

    public IReadOnlyList<SettlementRecord> Settlement(string biller) =>
        _received.Where(r => r.Biller == biller).ToList();

    // AquaCo rejects a payment above the bill amount. Every account owes 250.00 unless changed here.
    public decimal AquaBillDue(string account) => 250.00m;

    // ElectroCo bills are made up from the meter number so tests can predict them. Meters starting with 000 have no bill.
    public static bool ElectroHasBill(string meter) => meter.Length > 0 && !meter.StartsWith("000", StringComparison.Ordinal);

    public static decimal ElectroBillDue(string meter) => 100m + meter.Where(char.IsAsciiDigit).Sum(c => c - '0') * 37 % 900;
}
