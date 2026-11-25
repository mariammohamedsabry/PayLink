# PayLink — Phase 1 Requirements Pack

**Document:** Requirements Engineering  
**Project:** PayLink digital wallet and utility bill-payment backend  
**Phase:** 1 — Requirements, Design, and DevOps Foundation  
**Brief deadline:** Wednesday, 25 November 2026  

---

## 1. Purpose and scope

This document specifies the requirements for PayLink, a digital-wallet and utility bill-payment backend. It establishes the business context, stakeholders, prioritised functional requirements, measurable non-functional requirements, domain rules, architectural constraints, and documented design decisions and confirmation questions that govern the subsequent design.

### 1.1 Problem summary

PayLink is an Egypt-based bill-payment platform through which customers use a digital wallet to pay electricity, water, mobile top-up, and internet bills through a mobile application or an agent terminal. The platform coordinates bill inquiries, service fees, wallet funds, external billers, payment outcomes, customer notifications, and settlement reconciliation.

The system must protect customer funds while interacting with billers that use different protocols and response models. Payment requests may be repeated, a biller may respond asynchronously or after a delay, and a payment may fail after funds have been reserved. PayLink therefore requires an auditable ledger, controlled holds and releases, idempotent processing, an explicitly constrained payment lifecycle, and isolated biller integrations that can be extended without changing unrelated business logic.

### 1.2 Scope

The requirements in this document describe the target PayLink backend and establish the requirements baseline for Phase 1 requirements engineering, software design, and DevOps foundation. Phase 1 defines the requirements and design of the complete target system while providing only an empty application-and-database deployment skeleton. The full business workflows and biller integrations are part of the subsequent implementation phase.

### 1.3 Out of scope for Phase 1 implementation

- Implementing the complete PayLink business application and payment workflows.
- Implementing mock biller servers or complete external biller integrations.
- Implementing the ElectroCo API v2 change request.
- Evolving Notifications and Reconciliation into an event-driven or service-based architecture.
- Implementing the complete REST API, full database schema and migrations, all hard-case tests, or production deployment.

These items remain part of the target-system requirements or later project phase, as applicable; their inclusion here does not imply implementation during Phase 1.

---

## 2. Stakeholders and actors

### 2.1 System actors

The following actors interact directly with the PayLink system or its external integration boundary.

| System actor | Interest and responsibility |
|---|---|
| Customer | Registers, maintains a wallet, checks balances and history, inquires about bills, pays bills, and receives payment notifications. |
| Agent | Accepts customer payments through an agent terminal and may receive commission when an eligible payment completes. |
| Administrator | Manages billers, services, fee and limit configuration, and administrative settings. |
| Support Employee | Investigates payments, views payment history, blocks and unblocks accounts, and upgrades customers to the Verified level. |
| Biller | External utility or service provider that supplies bill information and receives payment requests or batch payment files. |

### 2.2 Other stakeholders

The following stakeholders have an interest in the system or project but are not system actors in the PayLink use cases.

| Stakeholder | Interest and responsibility |
|---|---|
| Developer / QA responsibility | Maintains modules, tests, diagrams, CI, and the deployable application foundation. |
| Operations / Finance | Needs accurate ledger records, settlement reconciliation, fee and commission records, and auditability. |
| Instructor / Teaching Assistant | Evaluates the required artefacts, technical decisions, and the ability to explain the work and its design decisions. |
| Management | Expects a backend that handles money correctly, can be extended with new billers, and can support high-demand periods. |
| Regulators | May be affected by PayLink's handling of customer funds, payment records, and auditability. |

External biller actors in the brief:

- **ElectroCo:** Electricity bills; REST/JSON; inquiry by meter number; response expected in under one second; payment is confirmed immediately.
- **AquaCo:** Water bills; SOAP-style XML over HTTP; response typically takes 2–4 seconds; rejects payments above the bill amount.
- **TopUpNet:** Mobile top-up; REST/JSON with an asynchronous outcome; initially responds `accepted` and later calls PayLink's callback URL with `success` or `failed`.
- **NetCo:** Internet bills; daily batch CSV process with no live inquiry; PayLink uploads a daily payment file and receives a result file the following morning. This integration is optional.

---

## 3. Domain vocabulary and core business rules

### 3.1 Domain terms

| Term | Meaning |
|---|---|
| Biller | Company that issues a bill and receives a payment. |
| Bill inquiry | Request to a biller for the amount owed before payment. |
| Wallet | Customer or agent account holding EGP, with available and held funds. |
| Ledger | Append-oriented record of money movements. Wallet balances are derived from ledger entries and are not overwritten directly. |
| Hold | Funds reserved for a payment but not yet finally spent. |
| Service fee | Fee PayLink charges for a payment. |
| Commission | Amount PayLink credits to an agent's wallet for an eligible completed agent-assisted payment. |
| Idempotency key | Unique request key that makes a repeated request have the effect of one request. |
| Settlement file | Biller-provided daily list of payments it received. |
| Reconciliation | Comparison of PayLink's records with a biller's settlement data, with differences flagged. |
| Refund | Release of held money back to the wallet after a failed payment, subject to the payment lifecycle rules. |

### 3.2 Payment lifecycle

A payment must be in exactly one of the states below. The design must not introduce additional transitions without an approved change to the project requirements.

| Current state | Event / condition | Next state |
|---|---|---|
| Initiated | Fraud checks pass and wallet has enough funds | FundsHeld |
| Initiated | Fraud check fails or funds are insufficient | Rejected |
| FundsHeld | Request sent to biller | SentToBiller |
| SentToBiller | Biller confirms | Completed |
| SentToBiller | Biller refuses | Failed |
| SentToBiller | No answer within timeout | Unknown |
| Unknown | Biller later confirms through callback, retry, or settlement file | Completed |
| Unknown | Biller later refuses, or reconciliation finds no payment | Failed |
| Failed | Hold released to the wallet | Refunded |

**Final states:** `Completed`, `Rejected`, and `Refunded`.

**Important restriction:** An `Unknown` payment must not be refunded automatically. Funds remain held until PayLink has sufficient evidence that the biller did not receive the payment. A `Failed` payment becomes `Refunded` when its hold is released.

The brief separately includes an optional user story for requesting a refund of a **Completed** payment with support approval. It does not define a corresponding Completed-to-refund state transition. This is a documented design decision, not an assumed lifecycle transition; see Section 8.

### 3.3 Fixed business rules

These values must be stored in configuration rather than hardcoded in business logic.

| Rule | Required value |
|---|---|
| Daily payment limit — basic account | 5,000 EGP |
| Daily payment limit — verified account | 30,000 EGP |
| Minimum single payment | 5 EGP |
| Maximum single payment | 10,000 EGP |
| Electricity service fee | Fixed 2.50 EGP |
| Water service fee | Fixed 2.50 EGP |
| Mobile top-up service fee | 1.5% of amount, minimum 1 EGP |
| Internet service fee | 2 EGP for amounts up to and including 200 EGP; 4 EGP above 200 EGP |
| Promotion | Fee is zero for one configured biller during configured start and end dates |
| Agent commission | 40% of the service fee, credited to the agent wallet when payment completes |
| Velocity rule | More than 5 payments in 60 seconds from one account blocks that account for 10 minutes |
| Live biller timeout | 10 seconds; payment becomes `Unknown` after timeout |
| Unknown payment retries | Re-query after 1, 5, and 15 minutes, up to 3 retries, then wait for reconciliation |
| Notification retry | An SMS or email that fails is retried 3 times, then marked undelivered |
| Money representation | Exact decimal types; never floating point |

### 3.4 Money and wallet invariants

1. All monetary amounts are denominated in EGP unless the brief is formally changed.
2. Monetary values use an exact decimal representation, not `float` or `double`.
3. Every wallet movement creates a ledger entry.
4. Available and held balances are derived from ledger entries; application code must not overwrite a stored balance as the source of truth.
5. A payment hold reserves the displayed total (bill amount plus service fee) before the biller is called, as illustrated in the project story.
6. A successful payment finalises the hold, records PayLink fee income, and records an agent commission where applicable.
7. A failed payment releases its hold. An unknown payment keeps its funds held until its outcome is known.
8. Concurrent payment attempts must not cause the wallet's available balance to become negative.
9. Repeated payment requests and repeated callbacks must not create duplicate charges, ledger movements, commission entries, or completion effects.
10. Daily payment limits count the bill amount only; service fees are excluded. The wallet must nevertheless have enough available funds for the bill amount plus the service fee.
11. The daily-limit amount must be reserved atomically with the wallet hold. Completed payments and active reserved payments in `FundsHeld`, `SentToBiller`, or `Unknown` count toward the applicable daily limit. A rejected attempt before a hold does not consume the limit. When a failed payment reaches `Refunded` and its hold is released, its daily-limit reservation is released as well.
12. Daily-limit reservation and wallet-hold creation must be atomic with respect to concurrent payment attempts, so two simultaneous requests cannot both consume the same remaining limit or wallet funds.
13. All local validation, including inquiry validity, amount limits, fee calculation, account status, fraud checks, and available-funds checks, must complete before funds are held and before the biller is called. The system must not create a `FundsHeld` payment and then classify a local validation error as `Rejected`, because that transition is not part of the defined lifecycle. Request-validation errors (malformed request, expired inquiry, disabled service) return an error and create no payment; account-status, velocity, limit and available-funds failures create a payment in `Rejected` (AD-20).
14. A successful payment finalises the held bill amount and fee. PayLink fee income and any agent commission are recorded through ledger movements in the same financial transaction boundary as the payment completion effects.

### 3.4.1 Ledger account model and posting rules

The ledger is the financial source of truth. Every posted movement must be traceable to a payment, top-up, hold, release, fee, commission, or authorised administrative adjustment. Ledger entries are append-only; corrections are made by compensating entries rather than editing or deleting posted entries.

The minimum logical account categories are:

| Account category | Purpose |
|---|---|
| Customer Wallet Liability | Represents funds owed by PayLink to customers in their wallets. |
| Agent Wallet Liability | Represents funds owed by PayLink to agents in their wallets. |
| Held Funds | Tracks customer funds reserved for payments whose final outcome is not yet known. |
| Biller Payable / Settlement Clearing | Tracks the amount due to a biller for a completed payment pending settlement. |
| PayLink Fee Revenue | Records the service-fee income earned by PayLink. |
| Agent Commission Payable | Tracks commission earned by an agent before it is credited to the agent wallet. |
| Funding / Top-up Clearing | Records the counterpart for simulated card funding or agent cash accepted into a wallet. |

The implementation must use balanced debit/credit postings for each journal transaction. At a minimum, a wallet top-up increases the relevant wallet liability against the applicable funding-clearing account; a hold reclassifies the customer's available wallet liability into held funds; a successful payment consumes the hold and records the biller payable and fee revenue; and a failed payment releases the hold back to the customer's available wallet liability. Where an agent commission is earned, the commission payable is recorded and then credited to the agent wallet through a corresponding ledger posting.

The exact database table structure and account-code naming are implementation details, but the logical categories and balanced-posting invariant above are the project baseline. No wallet balance may be changed without the corresponding balanced ledger transaction.

### 3.4.2 Velocity rule interpretation

A payment attempt is counted for velocity checking after authentication and basic request validation, immediately before the fraud decision. Distinct payment attempts are counted even if they are subsequently rejected by fraud or limit checks. Repeated requests using the same idempotency key are not counted as new attempts. The system applies the rule atomically to prevent concurrent requests from bypassing the threshold. More than five counted attempts within a rolling 60-second window blocks the account for 10 minutes.

### 3.4.3 Biller outcome and error handling

An explicit, authoritative biller refusal results in `Failed`. A live synchronous biller timeout after 10 seconds results in `Unknown`. A connection failure, connection reset, or other transport error where it is uncertain whether the biller received the request also results in `Unknown`. A fraud, limit, account-status or available-funds failure detected before funds are held and before the biller is contacted results in `Rejected`; a request-validation error creates no payment (AD-20). An `Unknown` payment retains its hold until an authoritative biller response or reconciliation result establishes the outcome. TopUpNet's asynchronous `accepted` acknowledgement is not subject to the synchronous 10-second timeout while waiting for the callback, but the callback wait is limited by a configurable maximum (default 30 minutes); after it the payment becomes `Unknown` (AD-19).

### 3.4.4 Rounding and precision

All stored monetary values use `DECIMAL(18,2)` in SQL Server and `decimal` in C#. Percentage fees and commission amounts are rounded to two decimal places using `MidpointRounding.AwayFromZero`. Calculations must be performed using decimal arithmetic before the final rounded value is stored.

**Design decision (AD-02):** Store monetary values as `DECIMAL(18,2)` and use C# `decimal` for all monetary calculations; never use `float` or `double`. Keep full decimal precision during intermediate calculations, then round the final fee or commission to two decimal places using round-half-up (midpoint away from zero) before posting it to the ledger. In .NET, implement this explicitly with `MidpointRounding.AwayFromZero` because the default `Math.Round` midpoint behaviour is different. This is an implementation convention: the brief mandates exact decimal arithmetic but does not prescribe this precision or rounding mode.


### 3.5 Required hard-case outcomes

The following scenarios are identified in Section 2.7 of the Project Brief and must be supported by the completed system. Each scenario is a required automated-test case in the final implementation phase.

| # | Situation | Required outcome |
|---|---|---|
| 1 | The mobile app sends the same payment twice because the network is slow. | One payment and one charge are created; the second request returns the first result. |
| 2 | ElectroCo takes 12 seconds to answer. | The payment becomes `Unknown`; the customer is told it is being processed; funds remain held. |
| 3 | AquaCo refuses a payment with an error code. | The payment enters `Failed`, its hold is released and the lifecycle advances it to `Refunded`, and the customer receives an SMS with a clear reason. |
| 4 | Two payments from the same wallet arrive simultaneously when the balance covers only one. | One payment succeeds and the other is `Rejected`; the available balance never becomes negative. |
| 5 | The SMS provider is unavailable when a payment completes. | The payment still completes; SMS delivery is retried and ultimately marked undelivered if all retries fail. |
| 6 | TopUpNet calls the callback twice with `success`. | The payment completes once; the duplicate callback is ignored and logged. |
| 7 | The nightly settlement file lists a payment that PayLink has recorded as `Failed`. | The discrepancy is flagged in the reconciliation report for support review. |
| 8 | A new biller is added. | Only a new biller integration and configuration are added; existing modules remain unchanged. |

---

## 4. Functional requirements — prioritised user stories

The following 28 stories preserve the functional requirement IDs and priorities from Section 3.2 of the Project Brief. Each story has acceptance criteria in Given/When/Then form. These criteria define expected behaviour without claiming that Phase 1 implements the complete system.

### FR-1 — Customer registration

**Priority:** Must

As a customer, I want to register for PayLink so that I can create an account and use wallet services.

- **Given** a person submits a full name, a phone number and a password (email is optional),
- **When** the values are valid and the phone number is not already registered,
- **Then** the system creates one customer account with the `Basic` verification level.
- **Given** a registration request omits the full name, phone number or password, contains an invalid value, or uses a phone number that is already registered,
- **When** the request is validated,
- **Then** the system rejects the request, identifies the field-level validation error, and does not create an account.

**Decision (AD-10):** The brief does not list registration fields. Registration uses full name, phone number (unique, needed for SMS), password, and an optional email.

### FR-2 — Upgrade verification level

**Priority:** Should

As a customer, I want my account to be upgraded to verified so that I can use the higher daily payment limit.

- **Given** a customer has a `Basic` account,
- **When** an authorised support employee upgrades the customer to `Verified`,
- **Then** the verification level changes to `Verified`, the daily payment limit becomes 30,000 EGP, and the action is written to the audit log.
- **Given** no support employee has upgraded the account,
- **When** the customer makes payments,
- **Then** the account remains `Basic` and the 5,000 EGP daily limit applies.

**Decision (AD-24):** Verification is simulated. A support employee changes the level; there are no documents and no external KYC provider.

### FR-3 — View wallet and transaction history

**Priority:** Must

As a customer, I want to view my available balance, held balance, and transaction history so that I can understand my wallet activity.

- **Given** the customer is authenticated and has a wallet,
- **When** the customer requests wallet details,
- **Then** the system returns the available balance, held balance, and the customer's transaction history.

### FR-4 — Top up wallet

**Priority:** Must

As a customer, I want to top up my wallet using a simulated card payment or agent cash so that I can fund future bill payments.

- **Given** a customer has a wallet and selects one of the supported top-up methods,
- **When** the simulated card top-up or agent-cash top-up is accepted,
- **Then** the wallet receives a corresponding ledger entry and its derived available balance reflects the top-up.
- **Given** a simulated card top-up is declined or an agent-cash top-up is not accepted,
- **When** the top-up attempt is processed,
- **Then** no credit is added to the wallet and no successful top-up ledger movement is recorded.

### FR-5 — Record every balance change in the ledger

**Priority:** Must

As a finance or operations stakeholder, I want every wallet balance change to be recorded in the ledger so that balances are traceable and auditable.

- **Given** a wallet-affecting transaction is accepted,
- **When** the transaction changes available or held funds,
- **Then** the system records the corresponding ledger entry or entries and derives the wallet balances from the ledger rather than directly overwriting them.

### FR-6 — Manage billers and services

**Priority:** Must

As an administrator, I want to add, edit, and disable billers and their services so that the available payment catalogue can be maintained.

- **Given** an administrator is authorised to manage the catalogue,
- **When** the administrator adds, edits, or disables a biller or service,
- **Then** the catalogue reflects the change and disabled billers or services are not offered as active options to customers.

### FR-7 — View billers and required input fields

**Priority:** Must

As a customer, I want to see available billers and the input fields each requires so that I can provide the correct information for an inquiry.

- **Given** the biller catalogue contains active services,
- **When** the customer views the catalogue or selects a service,
- **Then** the system displays the active billers and the required service input fields, such as a meter number or phone number.

### FR-8 — Run bill inquiry and preview total

**Priority:** Must

As a customer, I want to inquire about a bill and see its amount, fee, and total before paying so that I can review the amount to be charged.

- **Given** the customer selects an active biller service and supplies its configured required inquiry fields,
- **When** the inquiry succeeds and the biller returns a bill amount,
- **Then** the system displays the bill amount, the applicable service fee, and the total before payment is submitted.
- **Given** required inquiry fields are missing or the biller returns an inquiry error,
- **When** the inquiry is submitted,
- **Then** the system displays an inquiry validation/error result and does not present the inquiry as a payable bill.
- **Given** the selected service has no live inquiry (for example TopUpNet or NetCo),
- **When** the customer supplies the required fields and the amount to pay,
- **Then** the system produces a local quote with that amount, the applicable service fee and the total, without calling the biller (AD-21).

### FR-9 — Pay a bill from the wallet

**Priority:** Must

As a customer, I want to pay a bill using my wallet so that the biller receives payment without requiring me to pay at its office.

- **Given** the customer has a valid, unexpired bill inquiry and submits a payment request,
- **When** PayLink validates the request, account status, bill amount, applicable fees, fraud rules, daily and single-payment limits, and available wallet funds,
- **Then** all local checks are completed before any funds are held or any payment request is sent to the biller.
- **Given** a payment request is malformed, refers to an expired inquiry, or refers to a disabled service,
- **When** the request is validated,
- **Then** PayLink returns a validation error and creates no payment (AD-20).
- **Given** a valid inquiry,
- **When** the customer pays,
- **Then** the payment amount equals the inquiry's bill amount; partial or higher amounts are not accepted (AD-22).
- **Given** all local checks pass,
- **When** PayLink reserves the payment,
- **Then** creation of the payment hold and reservation of the bill amount against the customer's daily limit occur atomically, and the hold covers the bill amount plus the service fee.
- **Given** the hold and daily-limit reservation have been committed,
- **When** PayLink dispatches the payment to the biller,
- **Then** the payment follows only the lifecycle transitions in Section 3.2; the system does not repeat the payment submission merely to discover a delayed outcome.

### FR-10 — Idempotent payment request

**Priority:** Must

As a customer, I want a repeated request with the same idempotency key to return the original result so that network retries do not charge me twice.

- **Given** PayLink has already received a request with an idempotency key and the same customer submits the same payload again using that key,
- **When** the repeated request is received,
- **Then** PayLink returns the existing payment reference and its current state/result without creating another payment, hold, biller submission, fee, or ledger movement.
- **Given** an idempotency key has already been used with a different request payload,
- **When** the key is reused,
- **Then** PayLink rejects the conflicting request and does not create or change a payment.
- **Given** the original request is still being processed,
- **When** an identical retry is received,
- **Then** PayLink returns the same payment reference and current processing state rather than starting a second biller request.

### FR-11 — Enforce payment lifecycle

**Priority:** Must

As a PayLink operations stakeholder, I want every payment to follow only the lifecycle transitions defined in Section 2.5 of the official Project Brief and reproduced in Section 3.2 of this document so that payment outcomes remain valid and traceable.

- **Given** a payment is in one of the defined lifecycle states,
- **When** a payment event is processed,
- **Then** the system permits only a transition listed in the payment lifecycle table in Section 3.2 of this document and rejects or ignores an invalid transition without changing the payment state.

### FR-12 — Hold funds before biller call and release on failure

**Priority:** Must

As a customer, I want the payment amount to be held before the biller is called and released if the payment fails so that my wallet is protected.

- **Given** a payment has passed fraud checks and has sufficient available funds,
- **When** PayLink prepares to send it to the biller,
- **Then** the bill amount plus service fee is reserved by moving it from available funds to held funds before the biller call.
- **Given** the biller outcome is an authoritative failure and the payment enters `Failed`,
- **When** PayLink releases the hold,
- **Then** the released amount is recorded in the ledger and the payment advances from `Failed` to `Refunded`.
- **Given** the payment outcome is `Unknown`,
- **When** the system awaits a biller response or reconciliation evidence,
- **Then** the hold remains in place and no refund/release occurs.

### FR-13 — Handle timeout as Unknown and retry

**Priority:** Must

As a PayLink operations stakeholder, I want a payment timeout to become `Unknown` and be re-queried according to the retry schedule so that a late biller response is not mistaken for a failure.

- **Given** a synchronous/live biller has not responded within 10 seconds after the payment request is sent,
- **When** the timeout is reached,
- **Then** the payment becomes `Unknown`, the funds remain held, and PayLink schedules up to three outcome re-queries at 1, 5, and 15 minutes after entry into `Unknown`.
- **Given** an outcome re-query is due,
- **When** PayLink performs the check,
- **Then** it requests or retrieves the status of the existing payment using the status-check mechanism supported by that biller's contract; it never resubmits the original payment request as a retry.
- **Given** all three scheduled re-queries have been attempted and no authoritative outcome is available,
- **When** the retry schedule is exhausted,
- **Then** the payment remains `Unknown`, its funds remain held, and the case awaits authoritative callback or reconciliation evidence; it is not automatically marked `Failed` or `Refunded`.
- **Given** a biller does not provide a status-query operation,
- **When** PayLink handles the `Unknown` payment,
- **Then** it relies on the provider's documented callback or settlement mechanism and does not invent or call an unsupported status endpoint.

**TopUpNet exception:** TopUpNet's initial `accepted` response is an acknowledgement, not a final payment outcome. The payment remains `SentToBiller` while awaiting its asynchronous callback, and the payment is never resubmitted. The callback wait is limited by a configurable maximum (default 30 minutes, AD-19); when it expires the payment becomes `Unknown`, funds stay held, and the normal `Unknown` rules apply (callback, a status check only if TopUpNet supports one, or settlement/reconciliation).

### FR-14 — Accept asynchronous callbacks and ignore duplicates

**Priority:** Must

As a PayLink operations stakeholder, I want to accept TopUpNet's asynchronous callbacks and ignore duplicate callbacks so that delayed or repeated responses do not process a payment more than once.

- **Given** a payment has been sent to TopUpNet and its initial response is `accepted`,
- **When** PayLink records that acknowledgement,
- **Then** the payment remains `SentToBiller` and awaits the later callback; `accepted` is not treated as `Completed` or `Failed`.
- **Given** no callback arrives within the configured callback-wait maximum (default 30 minutes),
- **When** that time elapses,
- **Then** the payment moves from `SentToBiller` to `Unknown`, funds stay held, and no refund or resubmission occurs (AD-19).
- **Given** a callback is received for a known payment,
- **When** PayLink validates the callback using the authentication or integrity mechanism defined by the provider contract and checks its payment reference and event identity,
- **Then** a valid `success` callback moves the payment from `SentToBiller` or `Unknown` to `Completed`, and a valid authoritative `failed` callback moves it from `SentToBiller` or `Unknown` to `Failed`, in accordance with Section 3.2.
- **Given** the same callback or callback event is delivered more than once,
- **When** PayLink processes the repeated delivery,
- **Then** the duplicate is ignored and logged, with no repeated state change, ledger posting, fee, commission, or notification effect.
- **Given** a callback is unauthenticated, fails integrity validation, refers to an unknown payment, or attempts an invalid lifecycle transition,
- **When** PayLink receives it,
- **Then** PayLink does not apply a financial or payment-state change and records the event for investigation.

The callback authentication mechanism must be selected from the actual provider contract; the requirements do not assume that a particular signature, token, or shared-secret format is supported.

### FR-15 — Support the required biller integrations

**Priority:** Must

As a PayLink operations stakeholder, I want to support at least ElectroCo, AquaCo, and TopUpNet through integrations that handle their different protocols and behaviours so that customers can pay the required service types.

- **Given** the system is configured with the required biller integrations,
- **When** a request is routed to ElectroCo, AquaCo, or TopUpNet,
- **Then** the relevant integration handles the biller's specified protocol and response behaviour without exposing those protocol details to the payment-processing module.

**Scope note:** NetCo's daily batch integration is optional in the brief. The three named integrations above are the minimum required set for the final system, not a Phase 1 implementation task.

### FR-16 — Calculate fees and promotions

**Priority:** Must

As a PayLink operations stakeholder, I want service fees to follow the fixed, percentage, tiered, and promotional rules so that customers are charged the correct fee.

- **Given** a biller service, bill amount, and applicable configuration are available,
- **When** PayLink calculates the service fee,
- **Then** it applies the relevant configured rule: electricity/water fixed fee of 2.50 EGP; mobile 1.5% with a 1 EGP minimum; internet 2 EGP up to and including 200 EGP or 4 EGP above 200 EGP; or zero for the configured biller during an active promotion period.
- **Given** the selected biller is the configured promotional biller and the payment date/time is within the configured promotion period,
- **When** the fee is calculated,
- **Then** the service fee is zero for that eligible payment.

### FR-17 — Agent-assisted payment and commission

**Priority:** Should

As an agent, I want to assist a customer with a wallet top-up and bill payment and receive the applicable commission so that I can provide PayLink payment services.

- **Given** an agent accepts cash from a customer and records an agent-assisted top-up for that customer's wallet,
- **When** the top-up is accepted,
- **Then** the customer's wallet is credited through a ledger-recorded top-up transaction, and the agent and customer references are retained for audit.
- **Given** the customer has sufficient wallet funds after the top-up and the agent initiates an eligible bill payment on the customer's behalf,
- **When** the payment completes successfully,
- **Then** the bill payment is debited from the customer's wallet, the agent's involvement is recorded, and the agent wallet is credited with 40% of the service fee through ledger entries.
- **Given** the bill payment fails or remains `Unknown`,
- **When** its outcome is processed,
- **Then** no commission is credited until the payment reaches `Completed`.

**Design decision (AD-16):** Agent-assisted payment uses the customer's wallet as the source of bill-payment funds. The agent collects cash and records it as a top-up to the customer's wallet before initiating the bill payment. The brief specifies agent-assisted payment and commission but does not state the funding source; this choice keeps the wallet, hold, daily-limit, and ledger rules consistent.

### FR-18 — Enforce single-payment and daily limits

**Priority:** Must

As a PayLink operations stakeholder, I want payments above the single-payment or daily account limit to be rejected with a clear reason so that configured limits are enforced.

- **Given** the bill amount is below 5 EGP or above 10,000 EGP,
- **When** the customer attempts the payment,
- **Then** PayLink rejects it before placing a hold and returns a reason identifying the single-payment minimum or maximum that was exceeded.
- **Given** a service defines its own minimum or maximum amount in the catalogue,
- **When** the amount is validated,
- **Then** the stricter of the global limits (5 and 10,000 EGP) and the service limits applies (AD-23).
- **Given** the customer's completed bill amounts and active daily-limit reservations plus the new bill amount would exceed the account's daily limit,
- **When** the customer attempts the payment,
- **Then** PayLink rejects it before placing a hold and returns a reason identifying the applicable daily limit and verification level.
- **Given** the bill amount is within the single-payment range and the cumulative daily amount remains within the applicable limit,
- **When** all other required checks pass,
- **Then** the amount-limit check does not reject the payment and the bill amount is reserved atomically with the wallet hold.
- **Given** a payment is `FundsHeld`, `SentToBiller`, or `Unknown`,
- **When** the daily limit is calculated for another payment attempt on the same account and day,
- **Then** the active bill-amount reservation is included so concurrent or pending attempts cannot bypass the daily limit.
- **Given** a payment is rejected before a hold or later reaches `Refunded` after a confirmed failure,
- **When** the daily-limit usage is recalculated,
- **Then** no reservation remains for that rejected or refunded payment.

**Design decision (AD-03/AD-04/AD-15):** The single-payment and daily-limit thresholds apply to the bill amount, excluding the PayLink service fee. The wallet hold reserves the bill amount plus the service fee. Completed payments and active held/sent/unknown payments consume the daily limit; a failed payment's reservation is released only when the hold is released and the payment reaches `Refunded`.

### FR-19 — Apply velocity blocking

**Priority:** Should

As a PayLink operations stakeholder, I want to block an account for 10 minutes when it makes more than 5 payments in 60 seconds so that excessive payment velocity is controlled.

- **Given** an account submits distinct payment attempts that reach the velocity check,
- **When** more than 5 such attempts are recorded within the rolling 60-second window,
- **Then** the account is blocked from further payment activity for 10 minutes.
- **Given** a request is an idempotent replay of an already recorded request,
- **When** the replay is received,
- **Then** it is returned as the original request result and is not counted as an additional payment attempt.

**Design decision (AD-12):** Count each distinct new attempt when it reaches the velocity check, including an attempt later rejected by a subsequent check; exclude idempotent replays. This defines a consistent counting point without changing the brief's threshold of more than 5 in 60 seconds.

### FR-20 — Search payment by reference

**Priority:** Must

As a support employee, I want to search for a payment by its reference and see its full history so that I can investigate customer issues.

- **Given** a support employee is authorised to access payment support information,
- **When** the employee searches using a payment reference,
- **Then** the system returns the matching payment and its available history, including state changes and related recorded events.

### FR-21 — Block and unblock an account

**Priority:** Should

As a support employee, I want to block and unblock an account so that I can respond to account-related support or risk cases.

- **Given** a support employee is authorised to manage account status,
- **When** the employee blocks or unblocks an account,
- **Then** the account status is updated and the administrative action is recorded in the audit log.

### FR-22 — Notify customer on completion and failure

**Priority:** Must

As a customer, I want to receive an SMS and a push message when a payment completes or fails so that I know its outcome.

- **Given** a payment reaches `Completed` or `Failed`,
- **When** the corresponding outcome is recorded,
- **Then** PayLink initiates an SMS and a push notification for the recorded `Completed` or `Failed` outcome; an `Unknown` or still-pending payment does not receive a completion/failure notification and may receive the processing message required by hard case 2.

### FR-23 — Retry failed notifications

**Priority:** Should

As PayLink operations, I want failed SMS or email notifications to be retried three times and then marked undelivered so that temporary provider failures are handled and persistent failures are visible.

- **Given** an SMS or email delivery attempt fails,
- **When** the notification retry policy is applied,
- **Then** the system makes up to 3 additional delivery attempts after the initial failed attempt and marks the notification as undelivered if all 3 retries also fail.

### FR-24 — Change fee and limit configuration without redeployment

**Priority:** Should

As an administrator, I want to edit fee and limit values without redeploying the application so that business configuration can be updated safely.

- **Given** an administrator is authorised to change configuration,
- **When** the administrator updates a fee or limit value,
- **Then** the new value is saved as configuration and is used by subsequent applicable calculations or checks without requiring an application redeployment.

### FR-25 — Audit money movements and admin actions

**Priority:** Must

As PayLink operations, I want every money movement and administrative action written to an audit log so that important actions can be traced.

- **Given** a money movement or administrative action occurs,
- **When** the action is committed,
- **Then** the audit record captures who performed or caused it, when it occurred, and why, with the related transaction or action reference where available.

### FR-26 — Produce daily reconciliation report

**Priority:** Should

As PayLink finance or operations, I want a daily reconciliation report generated from a settlement file so that differences between PayLink and the biller can be investigated.

- **Given** a biller settlement file is received,
- **When** the reconciliation process compares it with PayLink's payment records,
- **Then** the system produces a daily report that identifies matched records and flags missing, unexpected, or otherwise discrepant records for support review.

### FR-27 — Request refund of a completed payment

**Priority:** Could

As a customer, I want to request a refund of a completed payment so that I can ask PayLink to review an eligible payment.

- **Given** a customer selects a completed payment,
- **When** the customer submits a refund request,
- **Then** the system records the request for support review and does not treat the request itself as an approved refund.
- **Given** a completed-payment refund request is awaiting support review,
- **When** an authorised support employee approves or declines the request,
- **Then** the system records the decision and its reviewer; approval does not trigger an automatic money movement or an undocumented payment-state transition.

**Decision boundary:** The brief requires support approval but does not define the financial workflow or payment-state transition for refunding a completed payment. The Phase 1 baseline therefore includes request and approval recording only; no Completed-to-Refunded transition or automatic reversal is assumed. See Section 8.

### FR-28 — View daily operational totals

**Priority:** Could

As an administrator, I want to view daily totals for payments, fees earned, commissions paid, and failures per biller so that I can monitor PayLink's daily activity.

- **Given** payment, fee, commission, and biller reference data are available for a selected day,
- **When** an administrator requests the daily totals,
- **Then** the system combines the relevant data to display payment totals, fee income, agent commissions, and failures grouped by biller.

---

## 5. Non-functional requirements

The following measurable quality requirements are based on Section 3.3 of the Project Brief. They describe target outcomes for the complete system; Phase 1 records how they will be verified later.

| ID | Quality attribute | Requirement / target | Verification approach |
|---|---|---|---|
| NFR-01 | Correctness | Duplicate-request and concurrency tests must produce zero double charges and zero negative wallet balances. | Automated tests that submit duplicate idempotency keys and concurrent payments against a wallet whose funds cover only one payment. |
| NFR-02 | Performance | The system must sustain 100 payments per second for 1 minute against the mock billers. | Load test; record throughput and whether the target is sustained for the full minute. |
| NFR-03 | Resilience | An outage of one biller must not stop payment processing for other billers. | Integration/resilience test: make one biller unavailable and verify another biller's flow remains operational. |
| NFR-04 | Modifiability | Adding a biller must require changes only to the Biller Integration module and configuration; existing modules remain unchanged. | Change-impact review using a new biller integration exercise and repository diff. |
| NFR-05 | Auditability | 100% of money movements must have an audit record containing who, when, and why. | Automated audit coverage test comparing committed money movements with their audit records. |
| NFR-06 | Testability | Domain logic must achieve at least 70% line coverage, measured in CI. | CI coverage report for the domain-logic code. |

**Measurement boundary:** These targets apply to the completed system. The Phase 1 CI foundation is separately required to build, lint, and run at least one test on every push; it is not required to demonstrate the final performance, resilience, or coverage targets.

---

**Financial integrity constraint:** Every ledger journal transaction must balance (total debits equal total credits), and wallet-affecting postings must be committed atomically with the corresponding payment or top-up state change. This invariant is verified by automated tests.

## 6. Layered Modular Monolith architecture and system modules

PayLink will use a **Layered Modular Monolith**. The application is one deployable backend, organised into four layers and eight logical modules. The layers define technical responsibilities and dependency direction; the modules group related business capabilities. The eight modules are not separate services or independently deployed applications.

### 6.1 Architecture layers

| Layer | Responsibility | PayLink concerns and examples |
|---|---|---|
| **1. Presentation Layer** | Exposes the system to external callers and translates transport-level requests and responses. It handles HTTP routing, request/response models, input validation at the API boundary, authentication/authorisation integration, and API documentation. It must not contain payment business rules or access the database directly. | ASP.NET Core Web API controllers/endpoints for customer, agent, admin, support, bill inquiry, payment, and callback requests. |
| **2. Application Layer** | Implements use cases and coordinates work across domain objects and ports/interfaces. It controls the order of operations, transaction boundaries, and interaction with external capabilities, while delegating business decisions to the Domain Layer. | Use cases such as register customer, inquire about bill, pay bill, process biller callback, request refund, send notification, and reconcile settlement. It defines the biller-facing application interface/port used by Payment Processing. |
| **3. Domain Layer** | Contains the core business model, business rules, invariants, and domain behaviour. It is independent of ASP.NET Core, SQL Server, network protocols, and infrastructure implementation details. | Customer, Agent, Wallet, Ledger Entry, Payment, Biller/Service concepts, payment-state rules, fee/commission policies, fraud rules, and domain-level validation. Exact class placement is refined in the design pack. |
| **4. Infrastructure Layer** | Provides technical implementations for persistence and external-system communication. It implements interfaces/ports required by the Application Layer and keeps technology-specific details out of business logic. | SQL Server persistence and repository implementations, schema migrations, transaction support, biller adapters, HTTP/SOAP/JSON communication, callback transport support, notification-provider clients, and settlement-file access. |

### 6.2 Layer interaction and dependency rules

The normal request flow is **Presentation → Application → Domain**, with the Application Layer using interfaces/ports whose technical implementations are supplied by the Infrastructure Layer. Infrastructure may depend on abstractions defined by the Application Layer and on domain types, but the Domain Layer must not depend on Infrastructure or Presentation. Presentation must not bypass the Application Layer to call repositories, adapters, or the database directly.

The layers are logical boundaries within one application and one deployment. They do not imply microservices, a message broker, or a distributed architecture. Internal module boundaries and interfaces should be kept clear without introducing unnecessary indirection.

### 6.3 Bill-payment operation across the layers

A typical bill payment follows this collaboration:

1. **Presentation Layer:** An ASP.NET Core endpoint receives the authenticated customer's payment request, including the bill inquiry/reference information and idempotency key, validates the request shape, and passes a command/request model to the Application Layer.
2. **Application Layer:** The Pay Bill use case coordinates the operation. It checks the idempotency record, obtains the required customer/wallet and bill/service information through application abstractions, and invokes the relevant domain behaviour.
3. **Domain Layer:** Domain objects and policies enforce applicable business rules: payment amount constraints, verification-based limits, fraud decisions, available-funds checks, fee/commission rules, and legal payment-state transitions. The wallet/ledger domain behaviour records the hold for the payment total before an external payment request is sent.
4. **Application Layer:** After the hold is recorded, the use case calls an application-defined biller interface (for example, `IBillerGateway`) using a biller/service identifier and a protocol-neutral payment request. Payment Processing depends on this abstraction, not on a provider-specific client.
5. **Infrastructure Layer:** The configured biller adapter implementing that interface translates the neutral request into the provider's protocol and field format, performs the external call, and translates the response into a protocol-neutral result. ElectroCo, AquaCo, and TopUpNet therefore have separate adapters behind the same integration boundary. Timeout and asynchronous callback transport details are handled at this boundary and passed back to the appropriate application use case.
6. **Application and Domain Layers:** The application use case applies the returned outcome through domain behaviour. A confirmed payment becomes `Completed`; an authoritative refusal becomes `Failed`; a live timeout becomes `Unknown` and leaves the funds held. The resulting ledger/audit records and payment state are persisted through Infrastructure implementations.
7. **Presentation Layer:** The endpoint returns the appropriate payment reference, current state, and customer-facing result. Notifications are initiated through the Notifications module; their delivery failure must not undo a completed payment.

The sequence above describes architectural responsibility and does not alter the payment lifecycle defined in Section 3.2.

### 6.4 Eight logical PayLink modules

The following eight logical modules retain the responsibilities defined in Section 3.1 of the Project Brief. Each module groups a cohesive business capability and has a clear public interface and its own tests. Within the selected monolith, modules are maintained as internal packages/namespaces rather than independently deployed services. A module may contain components in more than one layer; the four layers define technical responsibility and dependency direction, while module boundaries define business responsibility.

| Module | Responsibility from the Project Brief | Placement across the four layers | Related requirements |
|---|---|---|---|
| **Accounts and Wallet** | Customers, agents, verification levels, wallets, ledger entries, holds, top-ups, and refunds. | **Presentation:** account and wallet endpoints. **Application:** registration, verification, wallet queries, top-up, and refund-request use cases. **Domain:** customer, agent, wallet, ledger, hold, and account-status rules. **Infrastructure:** SQL Server persistence and transaction support. | FR-1, FR-2, FR-3, FR-4, FR-5, FR-12, FR-17, FR-21, FR-27 |
| **Biller Catalog** | Billers, services, required input fields (such as meter number and phone number), minimum and maximum amounts, and active/disabled status. | **Presentation:** catalogue and administration endpoints. **Application:** catalogue query and maintenance use cases. **Domain:** biller/service catalogue rules and configured amount constraints. **Infrastructure:** catalogue persistence. | FR-6, FR-7, FR-8, FR-18, FR-28 (biller grouping/reference data) |
| **Payment Processing** | Payment lifecycle, idempotency, and orchestration of the payment steps. | **Presentation:** payment and payment-history endpoints. **Application:** bill-inquiry and pay-bill use cases, idempotency coordination, outcome handling, and payment lookup. **Domain:** payment entity, lifecycle rules, and payment invariants. **Infrastructure:** payment and idempotency persistence. | FR-8, FR-9, FR-10, FR-11, FR-12, FR-13, FR-14, FR-18, FR-20, FR-27, FR-28 (payment totals and failures) |
| **Biller Integration** | One adapter per biller that hides its protocol, including timeout, retry, and callback handling. | **Presentation:** callback endpoint where required. **Application:** protocol-neutral biller port and callback/outcome use cases. **Infrastructure:** provider-specific adapters, transport clients, protocol translation, timeout handling, retry scheduling support, and callback transport. | FR-8, FR-13, FR-14, FR-15 |
| **Fees and Commissions** | Fixed, percentage, tiered, and promotional fee calculation, plus agent commission. | **Presentation:** fee/configuration endpoints where exposed. **Application:** fee configuration and calculation coordination during payment use cases. **Domain:** fee and commission policies/calculations. **Infrastructure:** configuration persistence. | FR-8, FR-16, FR-17, FR-24, FR-28 (fee income and commission totals) |
| **Notifications** | SMS, email, and push messages, message templates, and notification retry handling. | **Presentation:** notification administration endpoints only if required. **Application:** notification use cases, delivery coordination, and retry orchestration. **Domain:** notification outcome/status rules where needed. **Infrastructure:** SMS, email, and push provider clients and notification/retry persistence. | FR-22, FR-23 |
| **Fraud Checks** | Daily-limit, velocity, and blocked-account checks implemented as a chain of rules. | **Presentation:** no separate public API is required for rule execution; account block controls are exposed through authorised support endpoints. **Application:** invokes fraud checks before funds are held and coordinates account block actions. **Domain:** limit, velocity, and blocked-account rules. **Infrastructure:** retrieval and persistence of account status and payment-attempt data. | FR-18, FR-19, FR-21 |
| **Reconciliation** | Nightly comparison with settlement files and production of a difference report. | **Presentation:** authorised report-access endpoint. **Application:** reconciliation workflow and report generation. **Domain:** reconciliation result and discrepancy concepts/rules. **Infrastructure:** settlement-file access and persistence/query operations. | FR-26 |

**Cross-cutting responsibilities:** FR-25 applies to all modules that perform money movements or administrative actions. Audit records are created through application-level coordination and persisted through Infrastructure; this is a cross-cutting capability, not a ninth logical module. FR-20 is assigned to Payment Processing because it concerns payment lookup and history, while FR-26 belongs to Reconciliation because it concerns settlement comparison and discrepancy reporting. FR-28 is a cross-module reporting requirement: Payment Processing supplies payment totals and failures, Fees and Commissions supplies fee income and commission totals, and Biller Catalog supplies biller reference/grouping data. The report combines these data sources; no single module owns all of FR-28, and it does not create an additional logical module.

### 6.5 Biller Integration isolation

Payment Processing must not reference ElectroCo, AquaCo, or TopUpNet client classes, provider-specific data-transfer objects, HTTP/SOAP details, or provider error-code formats. The Application Layer defines protocol-neutral interfaces for bill inquiry and payment operations. Payment Processing invokes these interfaces; the Infrastructure Layer provides one adapter implementation per biller and translates between the common contract and each provider's protocol. Provider-specific callback payloads are translated at the integration boundary before the corresponding application use case processes the result.

Adding a biller must be achievable by adding its adapter and configuration, together with adapter-specific tests, without changing Payment Processing or unrelated business modules. Provider-specific details remain inside the corresponding adapter. This is an internal modular-monolith boundary; it does not require a separate process or service for each biller.

---

## 7. Technical constraints and design drivers

### 7.1 Required technology and architecture constraints

- Backend stack: **C# with ASP.NET Core Web API**, using **SQL Server** as the relational database. Keep this stack consistent across phases; record the exact .NET/runtime and SQL Server versions in the repository.
- Use a relational database with at least 10 tables in the full design; schema migrations must be stored in the repository.
- The final API must provide at least 20 documented REST endpoints using OpenAPI and at least one asynchronous flow.
- Use a **Layered Modular Monolith** with the Presentation, Application, Domain, and Infrastructure layers described in Section 6. The system remains one deployable application; do not split the eight modules into microservices.
- Keep the eight logical modules and their responsibilities defined in Section 6.4. Modules collaborate through clear interfaces and must not bypass the layer boundaries.
- Keep biller-specific protocols and provider models inside Infrastructure adapters. Payment Processing must depend on a protocol-neutral application interface, not on concrete biller clients.
- At least five design patterns must be applied in the final system for justified reasons. The brief suggests Adapter and Factory (billers), Strategy (fees), State (payment), Chain of Responsibility (fraud checks), Observer (notifications), and Command (retries). Select and apply patterns only where they solve an identified design problem.
- Use PlantUML or Mermaid source for the Phase 1 design diagrams.
- Use Docker, Docker Compose, GitHub Actions, and a unit-testing framework. The full target deployment uses a Dockerfile for each runnable component and Docker Compose to start the application, database, and mock billers. The Phase 1 skeleton is limited to an empty application and database.
- The full target CI/CD pipeline builds, lints, tests, reports coverage, builds images, and supports local deployment. The Phase 1 workflow must build, lint, and run at least one test on every push.
- The repository must be private, the `main` branch protected, and work must proceed through pull requests and issues.
- Changes should be reviewed against the requirements and tested before they are merged. Every change goes through a pull request and must pass the CI checks before it is merged.

### 7.2 Selected technology stack

**Selected stack:** C# with ASP.NET Core Web API on **.NET 10 LTS**, using **SQL Server 2022** as the relational database. These versions are the project baseline for all phases. Record the exact .NET SDK/runtime patch version and SQL Server image/build tag in repository configuration so local development and CI use the same versions. Before implementation, verify that the course lab and CI environment support this baseline; if not, document one compatible replacement pair and keep it fixed across phases. This technology choice does not change the Phase 1 scope: the Docker setup still starts an empty application and database rather than implementing the complete PayLink workflows.

### 7.3 Design drivers

The most important design drivers are:

1. **Financial correctness:** exact monetary representation, ledger-based balances, holds, and safe concurrent updates.
2. **Payment-state correctness:** only specified transitions; `Unknown` must retain funds until the outcome is established.
3. **Idempotency:** duplicate requests and callbacks must not repeat financial effects.
4. **Integration isolation:** biller-specific protocols must be hidden behind application-defined interfaces and Infrastructure adapters.
5. **Auditability:** money movements and administrative actions must be traceable.
6. **Modifiability:** adding a biller should require a new adapter and configuration rather than changes to Payment Processing or unrelated modules.
7. **Testability:** Domain rules and Application use cases should be testable independently of ASP.NET Core, SQL Server, and external biller systems; Infrastructure adapters should be testable against their provider contracts.
8. **Layer separation:** dependencies must point toward business rules; Domain must remain independent of Presentation and Infrastructure, and Presentation must access business capabilities through Application use cases.
9. **Maintainability:** each module has a cohesive responsibility and clear interfaces, while the four layers separate delivery, use-case orchestration, business rules, and technical details without creating distributed-system complexity.

---

## 8. Resolved ambiguities and design decisions

The Project Brief fixes the core business rules but leaves some implementation details unspecified. The decisions below establish the Phase 1 project baseline without changing any fixed business value, functional-requirement priority, or payment-state transition in the brief. A distinction is maintained between project design choices and provider-specific contract details that can only be verified when the mock integrations are supplied.

| ID | Ambiguity / question | Design decision / current treatment | Rationale and confirmation status |
|---|---|---|---|
| AD-01 | Which exact .NET/runtime and SQL Server versions will be used? | Use .NET 10 LTS for the ASP.NET Core application and SQL Server 2022 for the relational database. Record exact SDK, runtime, and SQL Server image/build versions in repository configuration and keep them fixed across phases. | Gives the project a reproducible supported baseline. Confirm the available lab/CI environment supports these versions before implementation; if not, record one compatible version pair in the repository before Phase 2 and do not change it silently. |
| AD-02 | What decimal precision and rounding mode apply to percentage fees and commissions? | Use `DECIMAL(18,2)` for stored EGP amounts. Calculate percentages using exact decimal arithmetic and round to two decimal places using round-half-up (midpoint away from zero) before posting ledger amounts. | The brief requires exact decimal types and Phase 2 changes ElectroCo amounts to piasters, but does not prescribe scale or rounding. This is a documented implementation convention, not a quoted brief rule. |
| AD-03 | Does the 5–10,000 EGP single-payment range apply to the bill amount or bill amount plus fee? | Apply the minimum and maximum to the bill amount. The service fee is calculated separately and added to the amount reserved from the wallet. | Keeps the payment amount validation distinct from PayLink's service charge. The brief does not explicitly settle this interpretation; adopt as the project baseline and seek TA confirmation. |
| AD-04 | Does the daily limit count bill amount only or bill amount plus service fee? | Count the bill amount toward the customer's daily payment limit; reserve bill amount plus service fee from the wallet. | Aligns daily payment-limit accounting with AD-03 while keeping wallet funds sufficient for the full debit. The brief does not explicitly settle this interpretation; seek TA confirmation. |
| AD-05 | Which calendar and time zone define a day for daily limits, promotions, and settlement? | Use `Africa/Cairo`; the daily-limit counter resets at 00:00 local time. Promotion start/end timestamps and daily reconciliation run dates use the same time zone. | PayLink is described as an Egypt-based service. This is an operational design decision; the brief does not state a time zone or settlement cutoff. |
| AD-06 | What happens if a biller callback conflicts with a later retry or settlement result? | Ignore and log exact duplicate outcomes. If two apparently authoritative outcomes conflict, do not apply a second financial effect, overwrite the accepted outcome, or invent a new payment state. Mark the payment for reconciliation/support investigation and retain the current ledger position. Apply a later outcome only when the biller's contract and reconciliation evidence establish which result is authoritative and the resulting state change is permitted by the lifecycle in Section 3.2. | Prevents duplicate charge/release. The brief requires duplicate callbacks to be ignored and discrepancies to be reviewed, but does not specify precedence for conflicting authoritative responses. |
| AD-07 | What evidence is sufficient to establish that an `Unknown` payment was not received by the biller? | Release the hold only after an authoritative biller refusal/failure response or a complete, authoritative reconciliation result that establishes the payment is absent from the relevant settlement data. A timeout, missing callback, exhausted retry schedule, incomplete file, or conflicting evidence alone is not sufficient. Until sufficient evidence exists, keep the payment `Unknown`, retain the hold, and flag the case for investigation. | Implements the brief's rule that `Unknown` funds remain held until the system is sure the biller did not receive payment. The exact evidence format is provider-contract specific and must be validated during integration. |
| AD-08 | How should the optional FR-27 refund of a `Completed` payment work? | In Phase 1, record the customer's request and support's approval decision only. Do not move money or add a `Completed`-to-`Refunded` transition until an authoritative course or business rule defines the refund workflow and biller-reversal treatment. | The brief requires a request and support approval but gives no financial workflow or lifecycle transition. This is deliberately bounded rather than inventing a state change. |
| AD-09 | Are push notifications retried, or only SMS/email? | Apply the specified three retries to failed SMS and email deliveries only. Initiate the push notification required by FR-22, but do not assume a push retry policy; record its delivery result. | Section 2.6 explicitly specifies SMS/email retries; FR-22 specifies SMS and push on completion/failure. The brief does not define push retries. |
| AD-10 | What authentication, registration and role procedures are required? | Customers register with full name, phone number (unique, used for SMS) and password; email is optional. Users sign in and receive a bearer token (JWT); passwords are stored only as hashes. Four roles apply: Customer, Agent, Administrator, Support Employee, with role-based authorisation. There is no external identity or KYC provider. | The brief defines no registration fields or identity process. These are the simplest decisions that support FR-1, FR-22 (SMS needs a phone number) and the actor permissions. Project baseline, not stated in the brief. |
| AD-11 | What fields are mandatory for each biller inquiry and payment request? | Required fields are catalogue configuration per service. Initial catalogue: ElectroCo needs a meter number; AquaCo a subscriber number; TopUpNet a phone number; NetCo (optional) a subscriber number. Field names are data, so they can be aligned with the supplied mock-biller contracts without code changes. | The brief gives meter number and phone number only as examples. The AquaCo and NetCo field names are project placeholders to be aligned with the mock contracts. |
| AD-12 | What is the exact interpretation of more than 5 payments in 60 seconds for rejected attempts and concurrent requests? | Count distinct new payment attempts when they reach the velocity check, including attempts rejected by later checks. Do not count idempotent replays as new attempts. Apply the rolling 60-second window atomically per account. | Gives deterministic semantics under retries and concurrency while preserving the exact brief threshold and 10-minute block. This is an implementation decision because the brief does not define the counting point. |
| AD-13 | How should the system distinguish a biller refusal from a transport error other than the defined timeout? | Treat an explicit, contract-defined biller refusal as `Failed`. If a transport error leaves the biller's outcome uncertain, treat it as `Unknown`, keep the hold, and seek an authoritative response/reconciliation result. | Avoids treating an uncertain delivery outcome as a confirmed refusal. Provider-specific error classification must be checked against each mock-biller contract. |
| AD-14 | What retention period and detailed access policy apply to ledger, audit, and payment history? | Enforce least-privilege role access and record the actor, timestamp, reason, and related reference for required audit events. Do not set a numeric retention period until the applicable legal/institutional requirement is confirmed; preserve records for the project demonstration and testing lifecycle. | The brief requires auditability and identifies possible regulatory exposure but supplies no retention duration or full permission matrix. A retention period must not be invented. |
| AD-15 | How are wallet movements represented and how is the ledger kept consistent? | Use balanced debit/credit journal postings and the logical account categories in Section 3.4.1: customer wallet liability, agent wallet liability, held funds, biller payable/settlement clearing, PayLink fee revenue, agent commission payable, and funding/top-up clearing. Every journal transaction must balance and be committed atomically with its related business operation. | The brief requires every balance change to be ledgered but does not prescribe a chart of accounts. This is the selected accounting design baseline. |
| AD-16 | Which wallet funds an agent-assisted bill payment? | The agent collects cash and records a top-up to the customer's wallet. The bill payment is then funded from the customer's wallet. Commission is credited to the agent wallet only after payment completion. | The brief specifies agent-assisted payment and commission but not the funding source. This choice keeps the customer payment, hold, limit, and ledger rules consistent. |
| AD-17 | Which payment attempts consume the daily limit while a payment is pending? | Count completed bill amounts and active reservations for payments in `FundsHeld`, `SentToBiller`, or `Unknown`. Reserve the amount atomically with the wallet hold. Release the reservation only for a pre-hold rejection or after a failed payment reaches `Refunded`. | Prevents simultaneous or unresolved payments from bypassing the daily limit. |
| AD-18 | What does the Unknown retry schedule retry? | The 1-, 5-, and 15-minute schedule checks the status of the existing payment using only a provider-supported status mechanism. It never resubmits the original payment request. If a provider has no status-query operation, use its documented callback or settlement mechanism. | Prevents a timeout from creating a duplicate biller payment and avoids assuming unsupported provider endpoints. |
| AD-19 | How is TopUpNet's asynchronous `accepted` response handled, and how long does PayLink wait for the callback? | `accepted` is an acknowledgement only: the payment stays in `SentToBiller` and is never resubmitted. The 10-second timeout applies to the request that obtains the acknowledgement. The callback wait is limited by a configurable maximum (default 30 minutes). If no callback arrives in that time the payment moves `SentToBiller` to `Unknown` (a transition already in the lifecycle), funds stay held, and the `Unknown` rules apply. | Without a limit a payment could stay in `SentToBiller` with funds held forever. The brief only says the callback arrives "minutes later"; the 30-minute default is a project decision. |
| AD-20 | How are validation errors and rejections handled relative to the hold? | Request-validation errors (malformed request, expired inquiry, disabled service) return an error and create no payment. Account-status, velocity, limit and available-funds failures are checked before any hold and create a payment in `Rejected` (`Initiated` to `Rejected`). The hold and the daily-limit reservation are created atomically; if that step fails because a concurrent request used the funds or limit, nothing is held and the payment goes `Initiated` to `Rejected`. The unlisted `FundsHeld` to `Rejected` transition is never used. | Keeps the implementation within the lifecycle supplied by the brief. |
| AD-21 | How does a bill inquiry work for services with no live inquiry (TopUpNet, NetCo)? | The inquiry is a local quote: the customer enters the required fields and the amount, and PayLink calculates the fee and total without calling the biller. Services with a live inquiry (ElectroCo, AquaCo) call the biller as described in FR-8. A catalogue flag per service says which mode applies. | Mobile top-up has no bill to look up and NetCo has no live inquiry in the brief, but FR-8 and FR-9 assume an inquiry step. |
| AD-22 | May a customer pay less or more than the bill amount? | No. The payment amount equals the bill amount from the inquiry (or the quoted amount for services without live inquiry). Partial and higher amounts are not accepted. | The brief does not mention partial payment, and AquaCo rejects amounts above the bill. |
| AD-23 | Which minimum and maximum apply when the global limits and a service's own limits differ? | The stricter of the two applies. Global limits are 5 and 10,000 EGP; per-service limits are optional catalogue values. | The brief defines both global limits and per-service min/max in the catalogue without saying which wins. |
| AD-24 | Who upgrades a customer to Verified? | A support employee changes the verification level, and the action is written to the audit log. No documents or external provider are involved. | The brief says a customer can be upgraded (Should) but defines no process. This is the simplest option. |

### 8.1 Provider-contract verification during implementation

The requirements and project design decisions above are the Phase 1 baseline. The following are implementation verification tasks, not unresolved requirements or permission to change the agreed behaviour:

1. Verify the selected .NET 10 LTS and SQL Server 2022 versions against the course lab and CI environment. If the environment cannot support them, record one compatible replacement before implementation and update the repository configuration consistently.
2. Map each supplied mock biller's exact request fields, response schema, refusal codes, status-check capability, callback authentication/integrity mechanism, and settlement evidence to its adapter.
3. Confirm the provider-specific mechanism for receiving TopUpNet callbacks and the available evidence for resolving `Unknown`. Do not invent unsupported endpoints or treat missing callbacks alone as proof of failure.
4. Implement any actual financial refund of a `Completed` payment only if an authoritative course/business rule defines the biller-reversal process and the separate authorised refund transaction. FR-27 itself remains a request and support decision workflow.

### 8.2 Review record

The review considered ledger completeness, agent funding source, daily-limit concurrency, Unknown-payment handling, retry semantics, asynchronous callbacks, local validation timing, idempotency, authentication, and the optional completed-payment refund. The project decisions are recorded in AD-01 through AD-24. Functional requirement IDs and their Must/Should/Could priorities remain unchanged from the Project Brief.

---

## 9. Requirement traceability and Phase 1 acceptance checklist

**Baseline control:** The 28 FR identifiers and their Must/Should/Could priorities are preserved from the Project Brief. The design decisions in Section 8 clarify implementation semantics only; they do not add lifecycle states or transitions, change required biller scope, or upgrade any Should/Could requirement.

### 9.1 Functional requirement traceability

The following table preserves all 28 functional requirement IDs and connects each story to its primary logical module, relevant hard-case test(s), and non-functional requirement(s), where applicable. Cross-cutting requirements may appear in more than one module or test.

| FR | User story | Primary module(s) | Related hard case(s) | Related NFR(s) |
|---|---|---|---|---|
| FR-1 | Customer registration | Accounts and Wallet | — | — |
| FR-2 | Upgrade verification level | Accounts and Wallet | — | — |
| FR-3 | View wallet and transaction history | Accounts and Wallet | — | NFR-05 |
| FR-4 | Top up wallet | Accounts and Wallet | — | NFR-01, NFR-05 |
| FR-5 | Record every balance change in the ledger | Accounts and Wallet; cross-cutting audit | 1, 3, 4, 6 | NFR-01, NFR-05 |
| FR-6 | Manage billers and services | Biller Catalog | 8 | NFR-04 |
| FR-7 | View billers and required input fields | Biller Catalog | 8 | NFR-04 |
| FR-8 | Run bill inquiry and preview total | Payment Processing; Biller Catalog; Biller Integration; Fees and Commissions | — | NFR-03 |
| FR-9 | Pay a bill from the wallet | Payment Processing; Accounts and Wallet; Fraud Checks; Biller Integration | 1, 2, 3, 4 | NFR-01, NFR-02, NFR-03 |
| FR-10 | Idempotent payment request | Payment Processing | 1 | NFR-01 |
| FR-11 | Enforce payment lifecycle | Payment Processing | 2, 3, 6, 7 | NFR-01 |
| FR-12 | Hold funds before biller call and release on failure | Accounts and Wallet; Payment Processing | 2, 3, 4 | NFR-01, NFR-05 |
| FR-13 | Handle timeout as Unknown and retry | Payment Processing; Biller Integration | 2 | NFR-03 |
| FR-14 | Accept asynchronous callbacks and ignore duplicates | Biller Integration; Payment Processing | 6 | NFR-01 |
| FR-15 | Support the required biller integrations | Biller Integration | 2, 3, 6, 8 | NFR-03, NFR-04 |
| FR-16 | Calculate fees and promotions | Fees and Commissions | — | NFR-01, NFR-05 |
| FR-17 | Agent-assisted payment and commission | Accounts and Wallet; Fees and Commissions; Payment Processing | — | NFR-01, NFR-05 |
| FR-18 | Enforce single-payment and daily limits | Fraud Checks; Biller Catalog | 4 | NFR-01 |
| FR-19 | Apply velocity blocking | Fraud Checks | — | NFR-01 |
| FR-20 | Search payment by reference | Payment Processing | 7 | NFR-05 |
| FR-21 | Block and unblock an account | Fraud Checks; Accounts and Wallet | — | NFR-05 |
| FR-22 | Notify customer on completion and failure | Notifications | 2, 3, 5 | NFR-03 |
| FR-23 | Retry failed notifications | Notifications | 5 | NFR-03 |
| FR-24 | Change fee and limit configuration without redeployment | Fees and Commissions; Fraud Checks; Biller Catalog | — | NFR-04 |
| FR-25 | Audit money movements and admin actions | Cross-cutting across all relevant modules | 1, 3, 4, 6, 7 | NFR-05 |
| FR-26 | Produce daily reconciliation report | Reconciliation | 7 | NFR-01, NFR-05 |
| FR-27 | Request refund of a completed payment | Accounts and Wallet; Support workflow | — | NFR-05 |
| FR-28 | View daily operational totals | Payment Processing; Fees and Commissions; Biller Catalog (reporting data sources) | — | NFR-05 |

### 9.2 Phase 1 submission acceptance checklist

The following checklist reflects the Phase 1 deliverables in Section 4 of the Student Brief. It distinguishes this requirements document from the separate design, DevOps, and prompt-log artefacts.

**Requirements pack (this document):**
- [x] Problem summary written in the project documentation.
- [x] Stakeholders identified, including Management and Regulators; system actors distinguished from other stakeholders.
- [x] 28 prioritised user stories, exceeding the minimum of 25, with the original FR IDs and Must/Should/Could priorities.
- [x] Given/When/Then acceptance criteria, including negative and boundary scenarios for key Must requirements.
- [x] Six measurable NFRs with verification approaches.
- [x] Ambiguities, design decisions, and questions requiring confirmation documented.

**Separate Phase 1 artefacts still required in the repository/submission:**
- [ ] `/docs/requirements.md` contains this final requirements pack.
- [ ] PDF export of the requirements pack is prepared and matches the Markdown version.
- [ ] `/docs/design/` contains editable PlantUML or Mermaid source (not screenshots) for the use-case diagram, domain class diagram, pay-a-bill sequence diagram, refund-a-failed-payment sequence diagram, payment state diagram, and ER diagram.
- [ ] The payment state diagram follows Section 2.5 of the Student Brief exactly.
- [ ] The full design includes a relational database model with at least 10 tables and migrations planned/stored as required for the implementation phase.
- [ ] Repository guidance documents the branch strategy and a repeatable validation process before changes are merged.
- [ ] Dockerfile and Docker Compose start an empty application and relational database for Phase 1.
- [ ] GitHub Actions builds, lints, and runs at least one test on every push.
- [ ] `/docs/prompt-log.md` contains at least five honest entries using the exact required columns: `Date`, `Author`, `Stage`, `Tool and model`, `Prompt`, `Summary of answer`, and `Verdict`.
- [ ] The prompt log documents at least two cases where the first AI answer was wrong or incomplete and the prompt was improved.
- [ ] The repository can be cloned, `docker compose up` starts the application, and the CI pipeline passes on the `phase-1` tag.

---

**End of Phase 1 Requirements Pack**
