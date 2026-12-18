namespace PayLink.Domain.Accounts;

public class User
{
    private User() { } // For Entity Framework Core.

    public User(string fullName, string phoneNumber, string passwordHash, string? email, UserRole role)
    {
        if (string.IsNullOrWhiteSpace(fullName)) throw new ArgumentException("Full name is required.", nameof(fullName));
        if (string.IsNullOrWhiteSpace(phoneNumber)) throw new ArgumentException("Phone number is required.", nameof(phoneNumber));
        if (string.IsNullOrWhiteSpace(passwordHash)) throw new ArgumentException("Password hash is required.", nameof(passwordHash));

        FullName = fullName.Trim();
        PhoneNumber = phoneNumber.Trim();
        PasswordHash = passwordHash;
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        Role = role;
        CreatedAt = DateTime.UtcNow;
    }

    public long UserId { get; private set; }
    public UserRole Role { get; private set; }
    public string FullName { get; private set; } = null!;
    public string PhoneNumber { get; private set; } = null!;
    public string? Email { get; private set; }
    public string PasswordHash { get; private set; } = null!;
    public DateTime CreatedAt { get; private set; }
}
