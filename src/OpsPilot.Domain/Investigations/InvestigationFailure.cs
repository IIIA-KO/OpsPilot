namespace OpsPilot.Domain.Investigations;

public sealed record InvestigationFailure
{
    public const int CodeMaxLength = 100;
    public const int MessageMaxLength = 500;

    public InvestigationFailure(string code, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        this.Code = StorableText.Cut(code, CodeMaxLength);
        this.Message = StorableText.Cut(message, MessageMaxLength);
    }

    public string Code { get; }

    public string Message { get; }

    public static InvestigationFailure From(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new InvestigationFailure(error.Code, error.Description);
    }
}
