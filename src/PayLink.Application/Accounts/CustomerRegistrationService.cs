using PayLink.Application.Abstractions;
using PayLink.Domain.Accounts;
using PayLink.Domain.Wallet;

namespace PayLink.Application.Accounts;

public sealed class CustomerRegistrationService(
    IAccountsWalletRepository repository,
    IPasswordHasher passwordHasher)
{
    public Task<RegistrationResult> RegisterAsync(
        RegistrationRequest request,
        CancellationToken cancellationToken = default) =>
        RegisterWithRoleAsync(request, UserRole.Customer, cancellationToken);

    // An agent runs a PayLink terminal and earns commission on payments made there (FR-17). Registered by an administrator.
    public Task<RegistrationResult> RegisterAgentAsync(
        RegistrationRequest request,
        CancellationToken cancellationToken = default) =>
        RegisterWithRoleAsync(request, UserRole.Agent, cancellationToken);

    private async Task<RegistrationResult> RegisterWithRoleAsync(
        RegistrationRequest request,
        UserRole role,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.FullName))
            throw new ArgumentException("Full name is required.", nameof(request));
        if (string.IsNullOrWhiteSpace(request.PhoneNumber))
            throw new ArgumentException("Phone number is required.", nameof(request));
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
            throw new ArgumentException("Password must contain at least 8 characters.", nameof(request));

        var phoneNumber = request.PhoneNumber.Trim();
        if (await repository.PhoneNumberExistsAsync(phoneNumber, cancellationToken))
            throw new InvalidOperationException("An account with this phone number already exists.");

        var user = new User(
            request.FullName,
            phoneNumber,
            passwordHasher.Hash(request.Password),
            request.Email,
            role);

        // The repository saves the user first to obtain its database-generated ID,
        // then creates the profile and wallet in the same database transaction.
        var created = await repository.AddCustomerAsync(user, cancellationToken);

        return new RegistrationResult(created.UserId, created.WalletId, "EGP");
    }
}
