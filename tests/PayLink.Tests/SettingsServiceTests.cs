using PayLink.Application.Abstractions;
using PayLink.Application.Settings;

namespace PayLink.Tests;

// FR-24: an administrator edits fee and limit values without redeploying. FR-25: every change is audited.
public class SettingsServiceTests
{
    private const string Actor = "admin:1";
    private const string Reason = "Fee review";

    private static (SettingsService Service, FakeSettingsStore Store, FakeAuditLog Audit) Create()
    {
        var store = new FakeSettingsStore();
        var audit = new FakeAuditLog();
        return (new SettingsService(store, audit), store, audit);
    }

    [Fact]
    public async Task Update_StoresTheNewValueAndAuditsWhoAndWhy()
    {
        var (service, store, audit) = Create();

        var result = await service.UpdateAsync("Fees:ElectroCo:Fixed", "3.00", Actor, Reason);

        Assert.Equal("3.00", result.Value);
        Assert.Equal("3.00", store.Effective["Fees:ElectroCo:Fixed"]);
        Assert.Equal(1, store.Saves);
        var record = Assert.Single(audit.Records);
        Assert.Equal(Actor, record.Actor);
        Assert.Equal("SettingChanged", record.Action);
        Assert.Equal(Reason, record.Reason);
        Assert.Equal("Setting", record.ReferenceType);
        Assert.Equal("Fees:ElectroCo:Fixed", record.ReferenceId);
    }

    [Theory]
    [InlineData("ConnectionStrings:PayLink")]
    [InlineData("Billers:ElectroCo:SigningSecret")]
    [InlineData("Billers:TopUpNet:CallbackSecret")]
    [InlineData("Payments:BillerTimeoutSeconds")]
    [InlineData("Nonsense")]
    public async Task Update_RefusesAKeyThatIsNotAnEditableFeeOrLimit(string key)
    {
        var (service, store, audit) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAsync(key, "1", Actor, Reason));

        Assert.Equal(0, store.Saves);
        Assert.Empty(audit.Records);
    }

    [Theory]
    [InlineData("Fees:ElectroCo:Fixed", "abc")]
    [InlineData("Fees:ElectroCo:Fixed", "-1")]
    [InlineData("Fees:TopUpNet:Rate", "1.5")]
    [InlineData("Payments:AgentCommissionRate", "2")]
    [InlineData("Payments:MinimumPayment", "0")]
    [InlineData("Limits:DailyBasic", "0")]
    public async Task Update_RefusesAnInvalidValue(string key, string value)
    {
        var (service, store, audit) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAsync(key, value, Actor, Reason));

        Assert.Equal(0, store.Saves);
        Assert.Empty(audit.Records);
    }

    [Fact]
    public async Task Update_RefusesAMinimumAboveTheMaximum()
    {
        var (service, store, _) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAsync("Payments:MinimumPayment", "20000", Actor, Reason));

        Assert.Equal("5", store.Effective["Payments:MinimumPayment"]);
    }

    [Fact]
    public async Task Update_RefusesAMaximumBelowTheMinimum() =>
        await Assert.ThrowsAsync<ArgumentException>(() => Create().Service.UpdateAsync("Payments:MaximumPayment", "1", Actor, Reason));

    [Fact]
    public async Task Update_RefusesABasicDailyLimitAboveTheVerifiedLimit() =>
        await Assert.ThrowsAsync<ArgumentException>(() => Create().Service.UpdateAsync("Limits:DailyBasic", "40000", Actor, Reason));

    [Fact]
    public async Task Update_RequiresWhoAndWhy_AndChangesNothingWithoutThem()
    {
        var (service, store, audit) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAsync("Fees:ElectroCo:Fixed", "3.00", Actor, " "));
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAsync("Fees:ElectroCo:Fixed", "3.00", " ", Reason));

        Assert.Equal("2.50", store.Effective["Fees:ElectroCo:Fixed"]);
        Assert.Equal(0, store.Saves);
        Assert.Empty(audit.Records);
    }

    [Fact]
    public async Task List_ReturnsEveryEditableSettingWithItsCurrentValue()
    {
        var (service, _, _) = Create();

        var settings = await service.ListAsync();

        Assert.Equal(12, settings.Count);
        Assert.Equal("2.50", settings.Single(s => s.Key == "Fees:AquaCo:Fixed").Value);
        Assert.Equal("30000", settings.Single(s => s.Key == "Limits:DailyVerified").Value);
        Assert.All(settings, s => Assert.False(string.IsNullOrWhiteSpace(s.Description)));
    }
}

internal sealed class FakeSettingsStore : ISettingsStore
{
    private readonly Dictionary<string, string> _staged = [];

    public Dictionary<string, string> Effective { get; } = new()
    {
        ["Payments:MinimumPayment"] = "5",
        ["Payments:MaximumPayment"] = "10000",
        ["Payments:AgentCommissionRate"] = "0.40",
        ["Fees:ElectroCo:Fixed"] = "2.50",
        ["Fees:AquaCo:Fixed"] = "2.50",
        ["Fees:TopUpNet:Rate"] = "0.015",
        ["Fees:TopUpNet:Minimum"] = "1",
        ["Fees:NetCo:Threshold"] = "200",
        ["Fees:NetCo:Low"] = "2",
        ["Fees:NetCo:High"] = "4",
        ["Limits:DailyBasic"] = "5000",
        ["Limits:DailyVerified"] = "30000"
    };

    public int Saves { get; private set; }

    public Task<IReadOnlyDictionary<string, string>> GetEffectiveAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(Effective));

    public Task SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        _staged[key] = value;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        foreach (var pair in _staged) Effective[pair.Key] = pair.Value;
        _staged.Clear();
        Saves++;
        return Task.CompletedTask;
    }
}
