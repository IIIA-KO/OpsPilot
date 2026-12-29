using OpsPilot.Application.RcaDocuments;
using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Api.RcaDocuments;

internal sealed record RcaDocumentResponse(
    Guid InvestigationId,
    int ResultVersion,
    string Status,
    int Revision,
    RcaSectionsResponse Sections,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? UpdatedBy,
    DateTimeOffset? ApprovedAt,
    string? ApprovedBy
)
{
    public static RcaDocumentResponse From(RcaDocumentDetails details) =>
        new(
            details.InvestigationId,
            details.ResultVersion,
            details.Status switch
            {
                RcaDocumentStatus.Draft => "draft",
                RcaDocumentStatus.Approved => "approved",
                _ => throw new ArgumentOutOfRangeException(nameof(details), details.Status, null),
            },
            details.Revision,
            RcaSectionsResponse.From(details.Sections),
            details.CreatedAt,
            details.UpdatedAt,
            details.UpdatedByName,
            details.ApprovedAt,
            details.ApprovedByName
        );
}

internal sealed record RcaSectionsResponse(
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
    public static RcaSectionsResponse From(RcaSections sections) =>
        new(
            sections.Problem,
            sections.Resources,
            sections.CauseChain,
            sections.Impact,
            sections.Actions,
            sections.Remediations,
            sections.Investigation,
            sections.OpenQuestions
        );
}
