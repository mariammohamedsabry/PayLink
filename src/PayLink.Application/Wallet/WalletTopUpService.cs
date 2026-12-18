using PayLink.Application.Abstractions;
using PayLink.Domain.Accounts;
using PayLink.Domain.Wallet;

namespace PayLink.Application.Wallet;

public sealed class WalletTopUpService(IAccountsWalletRepository repository)
{
    public async Task<TopUpResult> TopUpAsync(
        TopUpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.OwnerUserId <= 0)
            throw new ArgumentOutOfRangeException(nameof(request.OwnerUserId));

        var wallet = await repository.GetWalletByOwnerAsync(request.OwnerUserId, cancellationToken)
            ?? throw new KeyNotFoundException("Wallet was not found.");

        if (request.Method == TopUpMethod.AgentCash)
        {
            if (request.AgentUserId is null)
                throw new ArgumentException("Agent cash top-up requires an agent.", nameof(request));

            var agent = await repository.GetUserByIdAsync(request.AgentUserId.Value, cancellationToken);
            if (agent is null || agent.Role != UserRole.Agent)
                throw new InvalidOperationException("The specified agent does not exist or is not an agent.");
        }
        else if (request.AgentUserId is not null)
        {
            throw new ArgumentException("An agent ID is only valid for agent cash top-ups.", nameof(request));
        }

        var topUp = new TopUp(wallet.WalletId, request.Amount, request.Method, request.AgentUserId);
        topUp.Accept();

        var journal = JournalTransaction.CreateTopUp(wallet.WalletId, request.Amount);
        if (!journal.IsBalanced())
            throw new InvalidOperationException("The top-up journal is not balanced.");

        var topUpId = await repository.AddTopUpAndJournalAsync(topUp, journal, cancellationToken);

        return new TopUpResult(topUpId, topUp.Amount, topUp.Status, wallet.Currency);
    }
}
