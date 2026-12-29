using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Application.RcaDocuments;

public sealed record RcaDocumentDetails(
    Guid InvestigationId,
    int ResultVersion,
    RcaDocumentStatus Status,
    int Revision,
    RcaSections Sections,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? UpdatedByName,
    DateTimeOffset? ApprovedAt,
    string? ApprovedByName
);
