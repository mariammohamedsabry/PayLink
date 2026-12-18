using PayLink.Domain.Billers;
using PayLink.Application.BillerCatalog;

namespace PayLink.Application.Abstractions;

public interface IBillerCatalogRepository
{
    Task<IReadOnlyList<Biller>> GetActiveBillersAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<BillerServiceItem>> GetActiveServicesAsync(long billerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ServiceInputField>> GetActiveInputFieldsAsync(long serviceId, CancellationToken cancellationToken);
    Task<Biller?> GetBillerByIdAsync(long billerId, CancellationToken cancellationToken);
    Task<BillerServiceItem?> GetServiceByIdAsync(long serviceId, CancellationToken cancellationToken);
    Task<bool> BillerCodeExistsAsync(string code, long? exceptBillerId, CancellationToken cancellationToken);
    Task<bool> ServiceCodeExistsAsync(long billerId, string code, long? exceptServiceId, CancellationToken cancellationToken);
    Task AddBillerAsync(Biller biller, CancellationToken cancellationToken);
    Task AddServiceAsync(BillerServiceItem service, IReadOnlyList<InputFieldWriteRequest> inputFields, CancellationToken cancellationToken);
    Task ReplaceServiceInputFieldsAsync(long serviceId, IReadOnlyList<InputFieldWriteRequest> inputFields, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
