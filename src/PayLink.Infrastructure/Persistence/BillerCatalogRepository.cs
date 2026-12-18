using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Application.BillerCatalog;
using PayLink.Domain.Billers;

namespace PayLink.Infrastructure.Persistence;

public sealed class BillerCatalogRepository(PayLinkDbContext dbContext) : IBillerCatalogRepository
{
    public async Task<IReadOnlyList<Biller>> GetActiveBillersAsync(CancellationToken cancellationToken) =>
        await dbContext.Billers.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BillerServiceItem>> GetActiveServicesAsync(long billerId, CancellationToken cancellationToken) =>
        await dbContext.BillerServices.AsNoTracking()
            .Where(x => x.BillerId == billerId && x.IsActive)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ServiceInputField>> GetActiveInputFieldsAsync(long serviceId, CancellationToken cancellationToken) =>
        await dbContext.ServiceInputFields.AsNoTracking()
            .Where(x => x.BillerServiceId == serviceId && x.IsActive)
            .OrderBy(x => x.DisplayOrder)
            .ToListAsync(cancellationToken);

    public Task<Biller?> GetBillerByIdAsync(long billerId, CancellationToken cancellationToken) =>
        dbContext.Billers.SingleOrDefaultAsync(x => x.BillerId == billerId, cancellationToken);

    public Task<BillerServiceItem?> GetServiceByIdAsync(long serviceId, CancellationToken cancellationToken) =>
        dbContext.BillerServices.SingleOrDefaultAsync(x => x.BillerServiceId == serviceId, cancellationToken);

    public Task<bool> BillerCodeExistsAsync(string code, long? exceptBillerId, CancellationToken cancellationToken) =>
        dbContext.Billers.AnyAsync(x => x.Code == code && (!exceptBillerId.HasValue || x.BillerId != exceptBillerId.Value), cancellationToken);

    public Task<bool> ServiceCodeExistsAsync(long billerId, string code, long? exceptServiceId, CancellationToken cancellationToken) =>
        dbContext.BillerServices.AnyAsync(x => x.BillerId == billerId && x.Code == code
            && (!exceptServiceId.HasValue || x.BillerServiceId != exceptServiceId.Value), cancellationToken);

    public async Task AddBillerAsync(Biller biller, CancellationToken cancellationToken)
    {
        dbContext.Billers.Add(biller);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddServiceAsync(
        BillerServiceItem service,
        IReadOnlyList<InputFieldWriteRequest> inputFields,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        dbContext.BillerServices.Add(service);
        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var field in inputFields)
        {
            dbContext.ServiceInputFields.Add(new ServiceInputField(
                service.BillerServiceId, field.Name, field.Label, field.FieldType,
                field.IsRequired, field.DisplayOrder, field.MinLength, field.MaxLength,
                field.ValidationPattern));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ReplaceServiceInputFieldsAsync(
        long serviceId,
        IReadOnlyList<InputFieldWriteRequest> inputFields,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var existing = await dbContext.ServiceInputFields
            .Where(x => x.BillerServiceId == serviceId)
            .ToListAsync(cancellationToken);
        dbContext.ServiceInputFields.RemoveRange(existing);
        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var field in inputFields)
        {
            dbContext.ServiceInputFields.Add(new ServiceInputField(
                serviceId, field.Name, field.Label, field.FieldType,
                field.IsRequired, field.DisplayOrder, field.MinLength, field.MaxLength,
                field.ValidationPattern));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
