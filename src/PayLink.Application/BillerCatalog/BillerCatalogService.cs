using PayLink.Application.Abstractions;
using PayLink.Domain.Billers;

namespace PayLink.Application.BillerCatalog;

public sealed class BillerCatalogService(IBillerCatalogRepository repository)
{
    public async Task<IReadOnlyList<BillerModel>> GetActiveCatalogAsync(CancellationToken cancellationToken = default)
    {
        var billers = await repository.GetActiveBillersAsync(cancellationToken);
        var result = new List<BillerModel>(billers.Count);

        foreach (var biller in billers)
        {
            var services = await repository.GetActiveServicesAsync(biller.BillerId, cancellationToken);
            var serviceModels = new List<ServiceModel>(services.Count);
            foreach (var service in services)
            {
                var fields = await repository.GetActiveInputFieldsAsync(service.BillerServiceId, cancellationToken);
                serviceModels.Add(ToModel(service, fields));
            }

            result.Add(new BillerModel(
                biller.BillerId, biller.Code, biller.Name, biller.Description, biller.IsActive, serviceModels));
        }

        return result;
    }

    public async Task<ServiceModel?> GetActiveServiceAsync(long serviceId, CancellationToken cancellationToken = default)
    {
        var service = await repository.GetServiceByIdAsync(serviceId, cancellationToken);
        if (service is null || !service.IsActive) return null;

        var biller = await repository.GetBillerByIdAsync(service.BillerId, cancellationToken);
        if (biller is null || !biller.IsActive) return null;

        var fields = await repository.GetActiveInputFieldsAsync(serviceId, cancellationToken);
        return ToModel(service, fields);
    }

    public async Task<BillerModel> CreateBillerAsync(BillerWriteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var biller = new Biller(request.Code, request.Name, request.Description);
        if (await repository.BillerCodeExistsAsync(biller.Code, null, cancellationToken))
            throw new InvalidOperationException("A biller with this code already exists.");

        await repository.AddBillerAsync(biller, cancellationToken);
        return new BillerModel(biller.BillerId, biller.Code, biller.Name, biller.Description, biller.IsActive, []);
    }

    public async Task<BillerModel?> UpdateBillerAsync(long billerId, BillerWriteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var biller = await repository.GetBillerByIdAsync(billerId, cancellationToken);
        if (biller is null) return null;

        // The biller code is an integration identity and is intentionally immutable after creation.
        if (string.IsNullOrWhiteSpace(request.Code) || !string.Equals(biller.Code, request.Code.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Biller code cannot be changed after creation. Create a new biller instead.", nameof(request));

        biller.UpdateDetails(request.Name, request.Description);
        await repository.SaveChangesAsync(cancellationToken);
        var services = await repository.GetActiveServicesAsync(billerId, cancellationToken);
        var serviceModels = new List<ServiceModel>(services.Count);
        foreach (var service in services)
        {
            var fields = await repository.GetActiveInputFieldsAsync(service.BillerServiceId, cancellationToken);
            serviceModels.Add(ToModel(service, fields));
        }
        return new BillerModel(biller.BillerId, biller.Code, biller.Name, biller.Description, biller.IsActive, serviceModels);
    }

    public async Task<bool> SetBillerActiveAsync(long billerId, bool isActive, CancellationToken cancellationToken = default)
    {
        var biller = await repository.GetBillerByIdAsync(billerId, cancellationToken);
        if (biller is null) return false;
        biller.SetActive(isActive);
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<ServiceModel> CreateServiceAsync(long billerId, ServiceWriteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var biller = await repository.GetBillerByIdAsync(billerId, cancellationToken)
            ?? throw new KeyNotFoundException("Biller was not found.");
        if (!biller.IsActive) throw new InvalidOperationException("A service cannot be added to a disabled biller.");

        var service = new BillerServiceItem(billerId, request.Code, request.Name,
            request.MinimumAmount, request.MaximumAmount, request.InquiryMode);
        if (await repository.ServiceCodeExistsAsync(billerId, service.Code, null, cancellationToken))
            throw new InvalidOperationException("A service with this code already exists for this biller.");

        ValidateInputFields(request.InputFields);
        await repository.AddServiceAsync(service, request.InputFields, cancellationToken);
        var savedFields = await repository.GetActiveInputFieldsAsync(service.BillerServiceId, cancellationToken);
        return ToModel(service, savedFields);
    }

    public async Task<ServiceModel?> UpdateServiceAsync(long serviceId, ServiceWriteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var service = await repository.GetServiceByIdAsync(serviceId, cancellationToken);
        if (service is null) return null;
        if (string.IsNullOrWhiteSpace(request.Code) || !string.Equals(service.Code, request.Code.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Service code cannot be changed after creation.", nameof(request));

        service.UpdateDetails(request.Name, request.MinimumAmount, request.MaximumAmount, request.InquiryMode);
        ValidateInputFields(request.InputFields);
        await repository.ReplaceServiceInputFieldsAsync(serviceId, request.InputFields, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        var savedFields = await repository.GetActiveInputFieldsAsync(serviceId, cancellationToken);
        return ToModel(service, savedFields);
    }

    public async Task<bool> SetServiceActiveAsync(long serviceId, bool isActive, CancellationToken cancellationToken = default)
    {
        var service = await repository.GetServiceByIdAsync(serviceId, cancellationToken);
        if (service is null) return false;
        service.SetActive(isActive);
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static void ValidateInputFields(IReadOnlyList<InputFieldWriteRequest>? requests)
    {
        if (requests is null) throw new ArgumentNullException(nameof(requests));
        if (requests.Any(x => x is null || string.IsNullOrWhiteSpace(x.Name)))
            throw new ArgumentException("Every input field must have a name.", nameof(requests));
        if (requests.Select(x => x.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != requests.Count)
            throw new ArgumentException("Input field names must be unique within a service.", nameof(requests));
    }

    private static ServiceModel ToModel(BillerServiceItem service, IReadOnlyList<ServiceInputField> fields) =>
        new(service.BillerServiceId, service.Code, service.Name, service.MinimumAmount,
            service.MaximumAmount, service.Currency, service.InquiryMode, service.IsActive,
            fields.OrderBy(x => x.DisplayOrder).Select(x => new InputFieldModel(
                x.Name, x.Label, x.FieldType, x.IsRequired, x.DisplayOrder,
                x.MinLength, x.MaxLength, x.ValidationPattern)).ToList());
}
