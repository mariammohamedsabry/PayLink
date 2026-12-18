namespace PayLink.Domain.Wallet;

public enum AccountCategory
{
    CustomerWalletLiability,
    AgentWalletLiability,
    HeldFunds,
    BillerPayableClearing,
    PayLinkFeeRevenue,
    AgentCommissionPayable,
    FundingTopUpClearing
}

public enum LedgerDirection { Debit, Credit }
public enum JournalType { TopUp, Hold, HoldRelease, PaymentCompletion, Commission }
public enum HoldStatus { Active, Finalised, Released }
public enum TopUpMethod { SimulatedCard, AgentCash }
public enum TopUpStatus { Accepted, Declined }
