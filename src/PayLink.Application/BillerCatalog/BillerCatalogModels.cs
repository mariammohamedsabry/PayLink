using PayLink.Domain.Billers;

namespace PayLink.Application.BillerCatalog;

public sealed record InputFieldModel(
    string Name,
    string Label,
    InputFieldType FieldType,
    bool IsRequired,
    int DisplayOrder,
    int? MinLength,
    int? MaxLength,
    string? ValidationPattern);

public sealed record ServiceModel(
    long ServiceId,
    string Code,
    string Name,
    decimal MinimumAmount,
    decimal MaximumAmount,
    string Currency,
    InquiryMode InquiryMode,
    bool IsActive,
    IReadOnlyList<InputFieldModel> InputFields);

public sealed record BillerModel(
    long BillerId,
    string Code,
    string Name,
    string? Description,
    bool IsActive,
    IReadOnlyList<ServiceModel> Services);

public sealed record BillerWriteRequest(string Code, string Name, string? Description);

public sealed record ServiceWriteRequest(
    string Code,
    string Name,
    decimal MinimumAmount,
    decimal MaximumAmount,
    InquiryMode InquiryMode,
    IReadOnlyList<InputFieldWriteRequest> InputFields);

public sealed record InputFieldWriteRequest(
    string Name,
    string Label,
    InputFieldType FieldType,
    bool IsRequired,
    int DisplayOrder,
    int? MinLength = null,
    int? MaxLength = null,
    string? ValidationPattern = null);

public sealed record SetActiveRequest(bool IsActive);
