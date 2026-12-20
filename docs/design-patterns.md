# PayLink: Design pattern notes (Phase 2)

PayLink applies five patterns, each for a real problem: **Adapter (with Factory)**, **Strategy**, **State**, **Chain of Responsibility** and **Observer**.
Each note has the problem, the code before, the AI refactoring prompt and answer, my critique of the answer, and the final code.
Code is quoted from the repository history; the commit hash is given so it can be checked with `git show <hash>:<path>`.
The prompts are written here in English; the original conversations were in Arabic.

## Where each pattern lives

| Pattern | Problem it solves | Folders and files | Tests |
| :--- | :--- | :--- | :--- |
| Adapter | Every biller speaks a different protocol | `src/PayLink.Application/Payments/BillerGateway.cs` (port); `src/PayLink.Infrastructure/Billers/` (the four adapters) | `BillerGatewayTests`, `ElectroCoV2GatewayTests` |
| Factory | Choose the adapter by biller code without Payment Processing knowing any biller | `BillerGatewayFactory` in `BillerGateway.cs`; `src/PayLink.Infrastructure/Billers/BillerGatewayRegistration.cs` | `BillerGatewayTests`, `NewBillerTests` |
| Strategy | Fee rules differ per biller and must change without a redeploy | `src/PayLink.Domain/Fees/`; `src/PayLink.Application/Fees/`; `src/PayLink.Application/Settings/RuntimeSettings.cs` | `FeeCalculatorTests`, `RuntimeSettingsTests` |
| State | A payment may only make the transitions of section 2.5 | `src/PayLink.Domain/Payments/` | `PaymentLifecycleTests` |
| Chain of Responsibility | Fraud checks are separate rules that each stop or pass a payment | `src/PayLink.Application/Fraud/FraudRules.cs` | `FraudRulesTests` |
| Observer | Notifications follow a payment without being able to break it | `src/PayLink.Application/Abstractions/IPaymentObserver.cs`; `src/PayLink.Application/Messaging/`; `src/PayLink.Application/Notifications/`; `src/PayLink.Worker/` | `PaymentExtrasTests`, `MessagingTests` |

---

## 1. Adapter (with Factory)

**Problem.** ElectroCo uses JSON and answers at once, AquaCo uses SOAP-style XML and is slow, TopUpNet answers "accepted" and calls back later. `PaymentService` must run one flow for all of them with no `if (biller == ...)`.

**Code before.** The adapters were written together with their port (`40051be`), so the useful before/after is the ElectroCo v2 change request. The v1 adapter sends pounds and plain JSON:

```csharp
using var response = await http.PostAsJsonAsync(
    "electroco/payments",
    new { reference = request.Reference, meterNumber, amount = request.Amount },
    cancellationToken);
```

**AI prompt.**
> Role: senior .NET engineer. Context: PayLink pays bills through ElectroCo (REST/JSON, immediate), AquaCo (SOAP-style XML, 2 to 4 seconds, rejects an amount above the bill) and TopUpNet (REST/JSON, asynchronous callback). Constraints: the Application layer must not reference any concrete biller; a new biller must need only a new adapter and configuration; an unclear biller answer must never be treated as a refusal. Output: one port interface, one adapter per biller, and a factory that returns an adapter for a biller code.

**AI answer.** One interface `IBillerGateway` (`InquireAsync`, `PayAsync`), one adapter class per biller, and `BillerGatewayFactory`, a dictionary of the registered adapters by biller code. Each adapter returns `Confirmed`, `Refused` or `Accepted` and throws on anything it cannot interpret, so the payment becomes Unknown and the money stays held.

**My critique.** The structure was right, but the first draft of `PaymentService` held the customer's money *before* looking for the adapter. A biller added by an admin without an integration would have left a hold that nothing releases. I fixed the order in `a3b4f51`: the adapter is resolved first (`var gateway = _gateways.Get(command.BillerCode);`, with the comment "Resolve the integration before any money moves"). I kept the rule that only an explicit refusal is `Refused`, because refunding on a timeout could double charge.

**Final code** (`BillerGateway.cs`):

```csharp
public interface IBillerGateway
{
    string BillerCode { get; }
    Task<BillerInquiryResponse> InquireAsync(BillerInquiryRequest request, CancellationToken cancellationToken);
    Task<BillerPaymentResponse> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken);
}

public sealed class BillerGatewayFactory : IBillerGatewayFactory
{
    private readonly Dictionary<string, IBillerGateway> _gateways;

    public BillerGatewayFactory(IEnumerable<IBillerGateway> gateways) =>
        _gateways = gateways.ToDictionary(g => g.BillerCode, StringComparer.OrdinalIgnoreCase);

    public IBillerGateway Get(string billerCode) =>
        _gateways.TryGetValue(billerCode, out var gateway)
            ? gateway
            : throw new KeyNotFoundException($"No integration is registered for biller '{billerCode}'.");
}
```

**Change request (ElectroCo v2, `daeb68c`).** The new version changes field names, sends piasters and signs every request. Only the integration changed: a new `ElectroCoV2Gateway.cs`, the version switch in `BillerGatewayRegistration.cs`, the settings in `appsettings.json` and `docker-compose.yml`, the mock biller, and `ElectroCoV2GatewayTests.cs`. `PaymentService`, fees, fraud and notifications were not touched.

```csharp
if (endpoints.ElectroCoApiVersion == 2)
    AddBiller(services, new ElectroCoV2Gateway(NewClient(endpoints.ElectroCoBaseUrl), endpoints.ElectroCoSigningSecret));
else
    AddBiller(services, new ElectroCoGateway(NewClient(endpoints.ElectroCoBaseUrl)));
```

---

## 2. Strategy

**Problem.** Section 2.6 has three fee shapes: fixed (electricity, water), percentage with a minimum (mobile) and tiered (internet), plus a promotion. `PaymentService` must ask for a fee without knowing which shape applies. FR-24 adds that an admin must change the values without a redeploy.

**Code before** (`4adec85`, `src/PayLink.Api/PaymentProcessingRegistration.cs`). The strategies were built once, as a singleton, at start-up:

```csharp
services.AddSingleton<IFeeCalculator>(_ => new FeeCalculator(
    new Dictionary<string, IFeeStrategy>
    {
        ["ELECTROCO"] = new FixedFee(Decimal(configuration, "Fees:ElectroCo:Fixed")),
        ["AQUACO"] = new FixedFee(Decimal(configuration, "Fees:AquaCo:Fixed")),
        ["TOPUPNET"] = new PercentageFee(Decimal(configuration, "Fees:TopUpNet:Rate"), Decimal(configuration, "Fees:TopUpNet:Minimum")),
        ["NETCO"] = new TieredFee(...)
    },
    Promotion(configuration)));
```

**AI prompt.**
> Role: senior .NET engineer. Context: `IFeeCalculator` and the options objects are singletons read once at start-up, so an admin cannot change a fee or a limit without redeploying (FR-24). Constraints: secrets, connection strings and timeouts stay non-editable; the Domain must not depend on a configuration library; a changed value applies to the next payment; the change and its audit record are saved together. Output: compare at least two designs, recommend one with trade-offs, then implement it test-first.

**AI answer.** It compared three designs: a custom `IConfigurationProvider` that reloads, `IOptionsMonitor`, and rebuilding the option objects for each request from a settings lookup. It chose the third. `PaymentOptions`, `FraudOptions` and `IFeeCalculator` became scoped and are built by `RuntimeSettings.Build*` from `SettingsCache` (appsettings plus database overrides). Commits: red `4adec85`, green `764f173`, refactor `4aa596b`.

**My critique.** The design was sound, but the green commit left a limit behind: the daily limits (5,000 and 30,000) were still constants inside the `CustomerProfile` entity, so editing them in the database changed nothing and the upgrade response still showed the old number. I found it while reviewing, documented it as a known limit, and removed it in `4aa596b`: the limit now comes from `FraudOptions.DailyLimitFor(...)` in one place, with 3 new tests.

**Final code.** The strategies are unchanged (`src/PayLink.Domain/Fees/FeeStrategies.cs`):

```csharp
public interface IFeeStrategy { decimal Calculate(decimal amount); }

public sealed class FixedFee(decimal fee) : IFeeStrategy
{ public decimal Calculate(decimal amount) => fee; }

public sealed class PercentageFee(decimal rate, decimal minimumFee) : IFeeStrategy
{ public decimal Calculate(decimal amount) => Math.Max(minimumFee, amount * rate); }

public sealed class TieredFee(decimal threshold, decimal feeUpToThreshold, decimal feeAboveThreshold) : IFeeStrategy
{ public decimal Calculate(decimal amount) => amount <= threshold ? feeUpToThreshold : feeAboveThreshold; }
```

They are now built per request (`src/PayLink.Infrastructure/PaymentProcessingRegistration.cs`):

```csharp
services.AddScoped<IFeeCalculator>(sp =>
    RuntimeSettings.BuildFeeCalculator(sp.GetRequiredService<SettingsCache>().Get, sp.GetRequiredService<TimeProvider>()));
```

---

## 3. State

**Problem.** FR-11: a payment follows the life cycle of section 2.5 and no other transition. Without one authority, each service would carry its own status checks and a late callback could move a Completed payment to Failed.

**Code before.** There was no earlier version in the repository; the design was written with the `Payment` entity in `a3b4f51`. The version this replaces would repeat checks like these in every service (shown only to explain the problem, it was never committed):

```csharp
if (status == PaymentStatus.SentToBiller && (next == Completed || next == Failed || next == Unknown)) { ... }
else if (status == PaymentStatus.Unknown && (next == Completed || next == Failed)) { ... }
```

**AI prompt.**
> Role: senior .NET engineer. Context: the payment life cycle of section 2.5 of the brief: eight states and nine allowed transitions; Completed, Rejected and Refunded are final; an Unknown payment is never refunded directly. Constraints: no framework dependency in the Domain; an illegal transition must throw; every transition is recorded in a history for support (FR-20). Output: the entity, the rule that decides allowed transitions, and tests for allowed and forbidden transitions.

**AI answer.** A static `PaymentLifecycle` that holds the allowed transitions as a table, and one private method `Payment.MoveTo` that checks the table, throws `InvalidPaymentTransitionException`, adds a `PaymentStatusChange` to the history and updates the status. `MarkFundsHeld`, `Complete`, `Fail`, `MarkUnknown` and `Refund` only call `MoveTo`.

**My critique.** I checked the table row by row against section 2.5; all nine transitions matched and no extra transition was present, so nothing needed fixing. The main risk was a forbidden transition slipping through (for example Unknown to Refunded, which would return money without knowing the biller did not receive it). I kept the tests that pin it: `ForbiddenTransitions_AreRefused` and `UnknownPayment_CannotBeRefundedDirectly`. I also note that this is a table-driven state machine, not one class per state; it meets the brief's problem with much less code, and I describe it that way. The design later absorbed new behaviour without change: the Unknown re-query at 1, 5 and 15 minutes (`daeb68c`) only added two methods to `Payment.cs` and left `PaymentLifecycle.cs` untouched.

**Final code** (`PaymentLifecycle.cs` and `Payment.cs`):

```csharp
private static readonly Dictionary<PaymentStatus, PaymentStatus[]> Allowed = new()
{
    [PaymentStatus.Initiated]    = [PaymentStatus.FundsHeld, PaymentStatus.Rejected],
    [PaymentStatus.FundsHeld]    = [PaymentStatus.SentToBiller],
    [PaymentStatus.SentToBiller] = [PaymentStatus.Completed, PaymentStatus.Failed, PaymentStatus.Unknown],
    [PaymentStatus.Unknown]      = [PaymentStatus.Completed, PaymentStatus.Failed],
    [PaymentStatus.Failed]       = [PaymentStatus.Refunded],
    [PaymentStatus.Completed] = [], [PaymentStatus.Rejected] = [], [PaymentStatus.Refunded] = []
};

private void MoveTo(PaymentStatus next, string reason)
{
    if (!PaymentLifecycle.CanTransition(Status, next))
        throw new InvalidPaymentTransitionException(Status, next);

    if (next != PaymentStatus.Unknown) NextStatusCheckAt = null;
    _history.Add(new PaymentStatusChange(Status, next, reason));
    Status = next;
    UpdatedAt = DateTime.UtcNow;
}
```

---

## 4. Chain of Responsibility

**Problem.** Section 2.2 step 4 has three independent checks: blocked account, daily limit and velocity. They run in a fixed order, the first failure stops the payment with a clear reason, each rule must be testable alone, and a new rule must not mean editing the others.

**Code before** (green `e6faf90`). The rules were already a chain; the weakness was how `PaymentService` used it. The fraud check was optional and the "reject, save, return" block was repeated:

```csharp
private readonly IFraudCheck? _fraud;
...
if (_fraud is not null)
{
    var decision = await _fraud.CheckAsync(command.CustomerUserId, command.Amount, cancellationToken);
    if (!decision.Allowed)
    {
        payment.Reject(decision.Reason ?? "The payment was rejected by the fraud checks.");
        await _payments.SaveAsync(payment, cancellationToken);
        return ToResult(payment);
    }
}
```

The same three lines (reject, save, return) were also repeated for the amount range and for insufficient funds.

**AI prompt.**
> Role: senior .NET engineer doing a refactoring review. Context: `PaymentService.PayAsync` runs the fraud chain (`BlockedAccountRule`, `DailyLimitRule`, `VelocityRule`); all tests are green. Constraints: behaviour must not change; no new dependencies; all existing tests keep passing. Output: a list of smells in `PaymentService` with a minimal fix for each, then the changed code.

**AI answer.** Patch 10 (`4c8d4e4`, 214 tests green): the fraud check became a required constructor argument; the three "reject, save, return" copies became one private `RejectAsync`; the agent-commission code moved out of `CompleteAsync` into `CalculateCommissionAsync`. The notification code was left alone.

**My critique.** The deduplication was minor. The important problem was the one the AI's own green code created: with `IFraudCheck? fraud = null`, a payment could skip every fraud rule just because a caller forgot to pass the check. That is the same kind of hole the audit-log refactor closed, so I accepted making it required. The cost was a small change in seven test files (a `ScriptedFraudCheck.AllowAll` helper for tests that are not about fraud), which I judged acceptable because it removes the "no fraud check" state completely.

**Final code** (`src/PayLink.Application/Fraud/FraudRules.cs` and `PaymentService.cs`):

```csharp
public abstract class FraudRule
{
    private FraudRule? _next;
    public FraudRule SetNext(FraudRule next) { _next = next; return next; }

    public async Task<FraudDecision> CheckAsync(FraudCheckContext context, CancellationToken cancellationToken)
    {
        var decision = await EvaluateAsync(context, cancellationToken);
        if (!decision.Allowed || _next is null) return decision;
        return await _next.CheckAsync(context, cancellationToken);
    }

    protected abstract Task<FraudDecision> EvaluateAsync(FraudCheckContext context, CancellationToken cancellationToken);
}

// FraudChain builds the order: blocked account, then daily limit, then velocity
_head = new BlockedAccountRule();
_head.SetNext(new DailyLimitRule(data)).SetNext(new VelocityRule(data, options));

// PaymentService after the refactor
var decision = await _fraud.CheckAsync(command.CustomerUserId, command.Amount, cancellationToken);
if (!decision.Allowed)
    return await RejectAsync(payment, decision.Reason ?? "The payment was rejected by the fraud checks.", cancellationToken);
```

`FraudRulesTests` has 12 tests, including `BlockedAccount_StopsTheChainBeforeTheLaterRulesRun` and `DailyLimit_StopsTheChainBeforeVelocityRuns`.

---

## 5. Observer

**Problem.** When a payment completes or is refunded the customer gets an SMS and a push message (FR-22). A broken SMS provider must never stop or undo a payment (hard case 5), and `PaymentService` must not know what happens afterwards.

**Code before** (`e6faf90`). `PaymentNotificationObserver` implemented `IPaymentObserver` and wrote the notification rows inside the API process:

```csharp
foreach (var channel in Channels)
    await store.AddAsync(new Notification(payment.CustomerUserId, channel, message, payment.Reference, now), cancellationToken);
await store.SaveChangesAsync(cancellationToken);
```

**AI prompt.**
> Role: software architect. Context: notifications are created by an observer inside the API process. Phase 2 requires Notifications and Reconciliation to become event-driven and to run in docker compose, with an ADR comparing the alternatives. Constraints: a broker outage must not fail or delay a payment; no payment event may be lost; the payment service must keep working unchanged. Output: the design with alternatives and trade-offs, then the implementation.

**AI answer.** Keep the `IPaymentObserver` interface and swap the implementation. `PaymentEventObserver` writes the payment outcome to an `outbox_messages` table; `OutboxRelayService` in the API publishes it to RabbitMQ; a new `PayLink.Worker` container consumes it, queues the SMS and push messages, retries failures and runs reconciliation. Commit `ea8efc7`, ADR 0002. The old `PaymentNotificationObserver` was kept and is now called by the consumer (`PaymentOutcomeHandler`).

**My critique.** The design held up: `PaymentService.cs` is not among the 48 files of `ea8efc7`, and the switch is the registration `IPaymentObserver, PaymentNotificationObserver` becoming `IPaymentObserver, PaymentEventObserver`. The AI's first version of the worker project did not compile on my machine: it assumed `Microsoft.Extensions.Hosting` is available automatically, and the build failed until I added the package reference explicitly in the `.csproj`. That was the only build error in the patch; the RabbitMQ client calls, which I expected to be wrong, compiled the first time. I also tested the broker-down case by hand: with RabbitMQ stopped, a payment still ended Completed, and the messages appeared about 20 seconds after the broker returned. Because a broker may deliver an event twice, the consumer ignores a payment that already has its messages (`TheSameEventTwice_QueuesTheMessagesOnlyOnce`).

**Final code.** `src/PayLink.Application/Abstractions/IPaymentObserver.cs`:

```csharp
public interface IPaymentObserver
{
    Task OnPaymentChangedAsync(Payment payment, CancellationToken cancellationToken);
}
```

`src/PayLink.Application/Messaging/PaymentEventObserver.cs` (core):

```csharp
var routingKey = payment.Status switch
{
    PaymentStatus.Completed => EventRoutingKeys.PaymentCompleted,
    PaymentStatus.Refunded  => EventRoutingKeys.PaymentRefunded,
    _ => null
};
if (routingKey is null) return;
...
await outbox.AddAsync(new OutboxMessage(routingKey, EventJson.Serialize(message), now), cancellationToken);
await outbox.SaveChangesAsync(cancellationToken);
```

Tests: `BrokenObserver_NeverChangesThePaymentOutcome`, `SmsProviderDown_PaymentStillCompletesAndTheSmsEndsUndelivered` (hard case 5), `WhenTheBrokerIsDown_TheEventsStayInTheOutboxAndTheOrderIsKept`.
