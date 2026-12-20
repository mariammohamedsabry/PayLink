using PayLink.Domain.Audit;
using PayLink.Domain.Wallet;

namespace PayLink.Tests;

// FR-25 / NFR-05: every audit record says who did it, when, and why.
public class AuditRecordTests
{
    [Theory]
    [InlineData("", "Suspicious velocity")]
    [InlineData("   ", "Suspicious velocity")]
    [InlineData("support:7", "")]
    [InlineData("support:7", "   ")]
    public void Create_RequiresWhoAndWhy(string actor, string reason) =>
        Assert.Throws<ArgumentException>(() => AuditRecord.Create(actor, "AccountBlocked", reason));

    [Fact]
    public void Create_RequiresAnAction() =>
        Assert.Throws<ArgumentException>(() => AuditRecord.Create("support:7", " ", "Suspicious velocity"));

    [Fact]
    public void Create_KeepsWhoWhatWhyAndStampsTheTime()
    {
        var before = DateTime.UtcNow;

        var record = AuditRecord.Create(" support:7 ", "AccountBlocked", " Suspicious velocity ", "Customer", "42");

        Assert.Equal("support:7", record.Actor);
        Assert.Equal("AccountBlocked", record.Action);
        Assert.Equal("Suspicious velocity", record.Reason);
        Assert.Equal("Customer", record.ReferenceType);
        Assert.Equal("42", record.ReferenceId);
        Assert.InRange(record.OccurredAt, before, DateTime.UtcNow);
    }

    [Fact]
    public void ForJournal_RecordsWhoWhyAndLinksTheJournal()
    {
        var journal = JournalTransaction.CreateTopUp(1, 100m, "Wallet top-up");

        var record = AuditRecord.ForJournal(journal, "customer:5");

        Assert.Equal("customer:5", record.Actor);
        Assert.Equal("Wallet top-up", record.Reason);
        Assert.Equal("Journal.TopUp", record.Action);
        Assert.Equal("JournalTransaction", record.ReferenceType);
        Assert.Same(journal, record.Journal);
    }

    // NFR-05: whatever kind of journal moves money, it can be audited.
    [Fact]
    public void ForJournal_WorksForEveryKindOfMoneyMovement()
    {
        var journals = new (JournalTransaction Journal, string Action)[]
        {
            (JournalTransaction.CreateTopUp(1, 10m), "Journal.TopUp"),
            (JournalTransaction.CreateHold(1, 10m, "Hold for payment 1"), "Journal.Hold"),
            (JournalTransaction.CreateHoldRelease(1, 10m, "Payment 1 hold released"), "Journal.HoldRelease"),
            (JournalTransaction.CreatePaymentCompletion(1, 10m, 2.5m, "Payment 1 completed"), "Journal.PaymentCompletion"),
            (JournalTransaction.CreateAgentCommission(2, 1m, "Commission for payment 1"), "Journal.Commission")
        };

        foreach (var (journal, action) in journals)
        {
            var record = AuditRecord.ForJournal(journal, "system");
            Assert.Equal(action, record.Action);
            Assert.Equal(journal.Reason, record.Reason);
        }
    }

    [Fact]
    public void ForJournal_RequiresWho() =>
        Assert.Throws<ArgumentException>(() => AuditRecord.ForJournal(JournalTransaction.CreateTopUp(1, 10m), " "));
}
