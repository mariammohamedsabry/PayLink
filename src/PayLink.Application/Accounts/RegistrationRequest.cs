namespace PayLink.Application.Accounts;

public sealed record RegistrationRequest(
    string FullName,
    string PhoneNumber,
    string Password,
    string? Email);
