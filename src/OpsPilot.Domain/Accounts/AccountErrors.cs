namespace OpsPilot.Domain.Accounts;

public static class AccountErrors
{
    public static readonly Error InvalidCredentials =
        Error.Unauthorized("Accounts.InvalidCredentials", "The email or password is not correct.");

    public static readonly Error EmailTaken =
        Error.Conflict("Accounts.EmailTaken", "An account with this email already exists.");

    public static readonly Error NotFound =
        Error.NotFound("Accounts.NotFound", "The account does not exist.");

    public static readonly Error ConcurrentChange =
        Error.Conflict("Accounts.ConcurrentChange", "The account was changed at the same time. Try again.");

    public static readonly Error LastOwner =
        Error.Conflict("Accounts.LastOwner", "The account is the last active Owner of a workspace.");

    public static readonly Error InvalidEmail =
        Error.Validation("Accounts.InvalidEmail", "The email address is not valid.");

    public static readonly Error InvalidDisplayName =
        Error.Validation("Accounts.InvalidDisplayName", "The display name is empty or too long.");

    public static readonly Error InvalidPassword =
        Error.Validation("Accounts.InvalidPassword", "A password is required and may not be too long.");

    public static readonly Error InvalidCurrentPassword =
        Error.Problem("Accounts.InvalidCurrentPassword", "The current password is not correct.");

    public static readonly Error RegistrationDisabled =
        Error.Forbidden("Accounts.RegistrationDisabled", "Registration is not enabled.");

    public static readonly Error InvalidSetupCode =
        Error.Validation("Accounts.InvalidSetupCode", "The setup code is not correct, was already used or has expired.");

    public static readonly Error SetupFinished =
        Error.Conflict("Accounts.SetupFinished", "A workspace exists already. Use create-owner to add another one.");

    public static readonly Error Rejected =
        Error.Validation("Accounts.Rejected", "The account details were not accepted.");

    public static Error PasswordTooShort(int requiredLength) =>
        Error.Validation("Accounts.PasswordTooShort", $"Passwords must be at least {requiredLength} characters.");
}
