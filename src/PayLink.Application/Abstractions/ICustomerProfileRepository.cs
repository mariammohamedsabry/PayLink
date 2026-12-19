using PayLink.Domain.Accounts;

namespace PayLink.Application.Abstractions;

public interface ICustomerProfileRepository
{
    Task<CustomerProfile?> GetAsync(long userId, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
