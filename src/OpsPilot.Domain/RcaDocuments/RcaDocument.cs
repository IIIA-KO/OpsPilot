namespace OpsPilot.Domain.RcaDocuments;

public sealed class RcaDocument
{
    private RcaDocument()
    {
        this.Sections = null!;
    }

    public RcaDocument(
        Guid workspaceId,
        Guid investigationId,
        int resultVersion,
        RcaSections sections,
        Guid createdByUserId,
        DateTimeOffset now
    )
    {
        this.Id = Guid.CreateVersion7(now);
        this.WorkspaceId = workspaceId;
        this.InvestigationId = investigationId;
        this.ResultVersion = resultVersion;
        this.Sections = sections;
        this.Status = RcaDocumentStatus.Draft;
        this.Revision = 1;
        this.CreatedByUserId = createdByUserId;
        this.CreatedAt = now;
        this.UpdatedByUserId = createdByUserId;
        this.UpdatedAt = now;
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public Guid InvestigationId { get; }

    public int ResultVersion { get; private set; }

    public RcaSections Sections { get; private set; }

    public RcaDocumentStatus Status { get; private set; }

    public int Revision { get; private set; }

    public Guid CreatedByUserId { get; }

    public DateTimeOffset CreatedAt { get; }

    public Guid UpdatedByUserId { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? ApprovedByUserId { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    // An approval belongs to the text that was approved, so a change of the text removes it.
    public Result Edit(RcaSections sections, int revision, Guid userId, DateTimeOffset now)
    {
        if (revision != this.Revision)
        {
            return RcaDocumentErrors.Changed;
        }

        if (sections != this.Sections)
        {
            this.Replace(sections, userId, now);
        }

        return new Success();
    }

    public Result StartAgain(int resultVersion, RcaSections sections, int revision, Guid userId, DateTimeOffset now)
    {
        if (revision != this.Revision)
        {
            return RcaDocumentErrors.Changed;
        }

        this.ResultVersion = resultVersion;
        this.Replace(sections, userId, now);

        return new Success();
    }

    public Result Approve(int revision, Guid userId, DateTimeOffset now)
    {
        if (revision != this.Revision)
        {
            return RcaDocumentErrors.Changed;
        }

        if (this.Status == RcaDocumentStatus.Approved)
        {
            return new Success();
        }

        this.Status = RcaDocumentStatus.Approved;
        this.ApprovedByUserId = userId;
        this.ApprovedAt = now;
        this.Revision++;

        return new Success();
    }

    private void Replace(RcaSections sections, Guid userId, DateTimeOffset now)
    {
        this.Sections = sections;
        this.Status = RcaDocumentStatus.Draft;
        this.ApprovedByUserId = null;
        this.ApprovedAt = null;
        this.UpdatedByUserId = userId;
        this.UpdatedAt = now;
        this.Revision++;
    }
}
