namespace OpsPilot.Domain.Investigations;

public sealed class InvestigationIntegration
{
    private InvestigationIntegration()
    {
    }

    internal InvestigationIntegration(Guid workspaceId, Guid investigationId, Guid integrationId)
    {
        this.WorkspaceId = workspaceId;
        this.InvestigationId = investigationId;
        this.IntegrationId = integrationId;
    }

    public Guid WorkspaceId { get; }

    public Guid InvestigationId { get; }

    public Guid IntegrationId { get; }
}
