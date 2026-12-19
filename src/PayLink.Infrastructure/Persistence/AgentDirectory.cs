using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Domain.Accounts;

namespace PayLink.Infrastructure.Persistence;

public sealed class AgentDirectory(PayLinkDbContext dbContext) : IAgentDirectory
{
    public Task<long?> GetAgentWalletIdAsync(long agentUserId, CancellationToken cancellationToken) =>
        dbContext.Users
            .Where(user => user.UserId == agentUserId && user.Role == UserRole.Agent)
            .Join(dbContext.Wallets, user => user.UserId, wallet => wallet.OwnerUserId, (user, wallet) => (long?)wallet.WalletId)
            .SingleOrDefaultAsync(cancellationToken);
}
