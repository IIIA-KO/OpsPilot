using Microsoft.AspNetCore.Identity;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;

namespace OpsPilot.Infrastructure.Accounts;

internal static class IdentityErrors
{
    public static Error From(IdentityResult result, int requiredPasswordLength)
    {
        string[] codes = [.. result.Errors.Select(x => x.Code)];
        if (codes.Contains(nameof(IdentityErrorDescriber.DuplicateEmail))
            || codes.Contains(nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return AccountErrors.EmailTaken;
        }

        if (codes.Contains(nameof(IdentityErrorDescriber.ConcurrencyFailure)))
        {
            return AccountErrors.ConcurrentChange;
        }

        if (codes.Contains(nameof(IdentityErrorDescriber.InvalidEmail)))
        {
            return AccountErrors.InvalidEmail;
        }

        // Identity's own codes and texts are not part of the API, and some texts repeat the input.
        return new ValidationError(
            [
                .. codes
                    .Select(x => x == nameof(IdentityErrorDescriber.PasswordTooShort)
                        ? AccountErrors.PasswordTooShort(requiredPasswordLength)
                        : AccountErrors.Rejected)
                    .Distinct(),
            ]
        );
    }
}
