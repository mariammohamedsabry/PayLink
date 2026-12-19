using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Domain.Accounts;

namespace PayLink.Infrastructure.Persistence;

public sealed class CustomerProfileRepository(PayLinkDbContext dbContext) : ICustomerProfileRepository
{
    public Task<CustomerProfile?> GetAsync(long userId, CancellationToken cancellationToken) =>
        dbContext.CustomerProfiles.SingleOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
