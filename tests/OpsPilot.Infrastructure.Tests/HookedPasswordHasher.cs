using Microsoft.AspNetCore.Identity;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Tests;

internal sealed class HookedPasswordHasher : PasswordHasher<UserRecord>
{
    public Action<string>? AfterVerify { get; set; }

    public override PasswordVerificationResult VerifyHashedPassword(
        UserRecord user,
        string hashedPassword,
        string providedPassword
    )
    {
        PasswordVerificationResult result = base.VerifyHashedPassword(user, hashedPassword, providedPassword);
        this.AfterVerify?.Invoke(providedPassword);

        return result;
    }
}
