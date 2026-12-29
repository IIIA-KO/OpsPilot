namespace OpsPilot.Domain.RcaDocuments;

public sealed record RcaSections(
    string Problem,
    string Resources,
    string CauseChain,
    string Impact,
    string Actions,
    string Remediations,
    string Investigation,
    string OpenQuestions
)
{
    public const int Count = 8;
    public const int SectionMaxLength = 10_000;

    public static Result<RcaSections> Create(
        string? problem,
        string? resources,
        string? causeChain,
        string? impact,
        string? actions,
        string? remediations,
        string? investigation,
        string? openQuestions
    )
    {
        var sections = new RcaSections(
            Clean(problem),
            Clean(resources),
            Clean(causeChain),
            Clean(impact),
            Clean(actions),
            Clean(remediations),
            Clean(investigation),
            Clean(openQuestions)
        );
        string[] texts = sections.Texts();
        List<Error> errors = [];
        if (texts.Any(x => x.Length > SectionMaxLength))
        {
            errors.Add(RcaDocumentErrors.SectionTooLong);
        }

        if (texts.Any(x => x.Contains('\0')))
        {
            errors.Add(RcaDocumentErrors.InvalidText);
        }

        return errors.Count > 0 ? new ValidationError([.. errors]) : sections;
    }

    private static string Clean(string? text) =>
        (text ?? string.Empty).ReplaceLineEndings("\n").Trim();

    private string[] Texts() =>
    [
        this.Problem,
        this.Resources,
        this.CauseChain,
        this.Impact,
        this.Actions,
        this.Remediations,
        this.Investigation,
        this.OpenQuestions,
    ];
}
