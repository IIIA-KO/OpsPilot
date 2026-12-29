namespace OpsPilot.Domain.RcaDocuments;

public static class RcaDocumentErrors
{
    public static readonly Error NotFound =
        Error.NotFound("RcaDocuments.NotFound", "This investigation has no RCA document yet.");

    public static readonly Error AlreadyExists =
        Error.Conflict("RcaDocuments.AlreadyExists", "This investigation already has an RCA document.");

    public static readonly Error Changed =
        Error.Conflict("RcaDocuments.Changed", "Someone else changed the document. Load the latest version, then try again.");

    public static readonly Error RevisionRequired =
        Error.Validation("RcaDocuments.RevisionRequired", "Name the revision of the document that you have read.");

    public static readonly Error SectionTooLong = Error.Validation(
        "RcaDocuments.SectionTooLong",
        $"Every section must be at most {RcaSections.SectionMaxLength} characters."
    );

    public static readonly Error InvalidText =
        Error.Validation("RcaDocuments.InvalidText", "The document must not contain NUL characters.");
}
