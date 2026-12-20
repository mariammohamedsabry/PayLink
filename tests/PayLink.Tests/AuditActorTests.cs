using PayLink.Application.Audit;

namespace PayLink.Tests;

// The "who" of a money movement (FR-25): "system" unless the API says otherwise.
public class AuditActorTests
{
    [Fact]
    public void WithoutAnActor_MoneyMovementsAreAttributedToTheSystem() =>
        Assert.Equal("system", new AuditActor().Name);

    [Fact]
    public void Set_TrimsAndKeepsTheActor()
    {
        var actor = new AuditActor();

        actor.Set(" customer:5 ");

        Assert.Equal("customer:5", actor.Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Set_RefusesABlankActor(string blank) =>
        Assert.Throws<ArgumentException>(() => new AuditActor().Set(blank));
}
