using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Accounts;

internal sealed class DummyPasswordHash
{
    private string? _value;

    public string Get(IPasswordHasher<UserRecord> hasher) =>
        this._value ??= hasher.HashPassword(new UserRecord(), Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
}
