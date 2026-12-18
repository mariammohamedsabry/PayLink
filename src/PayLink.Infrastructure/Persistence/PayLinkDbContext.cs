using Microsoft.EntityFrameworkCore;

namespace PayLink.Infrastructure.Persistence;

public class PayLinkDbContext : DbContext
{
    public PayLinkDbContext(DbContextOptions<PayLinkDbContext> options)
        : base(options)
    {
    }
}
