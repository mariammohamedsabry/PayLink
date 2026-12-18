using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Infrastructure.Persistence;

/// <summary>
/// Provides EF Core tooling with a DbContext without starting the API host.
/// Set ConnectionStrings__PayLink to the target SQL Server connection string
/// before running database-update commands. A local placeholder is sufficient
/// when generating a migration because migration scaffolding does not connect.
/// </summary>
public sealed class PayLinkDbContextFactory : IDesignTimeDbContextFactory<PayLinkDbContext>
{
    public PayLinkDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__PayLink")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=PayLinkDb;Trusted_Connection=True;TrustServerCertificate=True;";

        var options = new DbContextOptionsBuilder<PayLinkDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new PayLinkDbContext(options);
    }
}
