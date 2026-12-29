namespace OpsPilot.Domain.Workspaces;

public static class InvitationErrors
{
    public static readonly Error Invalid = Error.Validation(
        "Invitations.Invalid",
        "The invitation link is not correct, was already used or withdrawn, or has expired. Ask for a new one."
    );

    public static readonly Error NotFound =
        Error.NotFound("Invitations.NotFound", "The invitation does not exist.");

    public static readonly Error InvalidEmail =
        Error.Validation("Invitations.InvalidEmail", "The email address is not valid.");

    public static readonly Error OwnerRole = Error.Validation(
        "Invitations.OwnerRole",
        "An invitation cannot make somebody an Owner. Invite them with another role and change it afterwards."
    );

    public static readonly Error OtherAccount = Error.Forbidden(
        "Invitations.OtherAccount",
        "This invitation is for another email address. Sign in with that account."
    );

    public static readonly Error TooMany = Error.Conflict(
        "Invitations.TooMany",
        $"A workspace can have at most {WorkspaceLimits.MaximumOpenInvitations} open invitations. Withdraw some first."
    );
}
