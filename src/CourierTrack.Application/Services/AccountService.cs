using CourierTrack.Application.Abstractions;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;

namespace CourierTrack.Application.Services;

public interface IAccountService
{
    Task<AppUser?> ValidateAsync(string email, string password, CancellationToken ct = default);
    Task<AppUser> RegisterCustomerAsync(string fullName, string email, string phone, string password, CancellationToken ct = default);
    Task<bool> EmailTakenAsync(string email, CancellationToken ct = default);
}

public sealed class AccountService(IUserRepository users, IPasswordService passwords, IUnitOfWork uow) : IAccountService
{
    public async Task<AppUser?> ValidateAsync(string email, string password, CancellationToken ct = default)
    {
        var user = await users.GetByEmailAsync(email.Trim().ToLowerInvariant(), ct);
        return user is not null && passwords.Verify(user.PasswordHash, password) ? user : null;
    }

    public async Task<AppUser> RegisterCustomerAsync(string fullName, string email, string phone, string password, CancellationToken ct = default)
    {
        email = email.Trim().ToLowerInvariant();
        if (await EmailTakenAsync(email, ct)) throw new DomainException("An account with this email already exists.");

        var user = new AppUser
        {
            FullName = fullName.Trim(),
            Email = email,
            Phone = phone.Trim(),
            Role = UserRole.Customer,
            PasswordHash = passwords.Hash(password)
        };
        await users.AddAsync(user, ct);
        await uow.SaveChangesAsync(ct);
        return user;
    }

    public async Task<bool> EmailTakenAsync(string email, CancellationToken ct = default)
        => await users.GetByEmailAsync(email.Trim().ToLowerInvariant(), ct) is not null;
}
