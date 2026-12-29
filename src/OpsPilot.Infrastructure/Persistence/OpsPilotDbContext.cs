using Microsoft.EntityFrameworkCore;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.RcaDocuments;
using OpsPilot.Infrastructure.Jobs;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class OpsPilotDbContext : DbContext
{
    public OpsPilotDbContext(DbContextOptions<OpsPilotDbContext> options)
        : base(options)
    {
    }

    public DbSet<Investigation> Investigations => this.Set<Investigation>();

    public DbSet<Integration> Integrations => this.Set<Integration>();

    public DbSet<EvidenceItem> Evidence => this.Set<EvidenceItem>();

    public DbSet<EvidenceCollection> EvidenceCollections => this.Set<EvidenceCollection>();

    public DbSet<EvidenceRequest> EvidenceRequests => this.Set<EvidenceRequest>();

    public DbSet<AnalysisRequest> AnalysisRequests => this.Set<AnalysisRequest>();

    public DbSet<AnalysisRun> AnalysisRuns => this.Set<AnalysisRun>();

    public DbSet<AIProviderConnection> AIProviders => this.Set<AIProviderConnection>();

    public DbSet<InvestigationResult> InvestigationResults => this.Set<InvestigationResult>();

    public DbSet<RcaDocument> RcaDocuments => this.Set<RcaDocument>();

    public DbSet<WorkspaceRecord> Workspaces => this.Set<WorkspaceRecord>();

    public DbSet<UserRecord> Users => this.Set<UserRecord>();

    public DbSet<MembershipRecord> Memberships => this.Set<MembershipRecord>();

    public DbSet<BackgroundJob> Jobs => this.Set<BackgroundJob>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => this.Set<IdempotencyRecord>();

    public DbSet<UserSessionRecord> UserSessions => this.Set<UserSessionRecord>();

    public DbSet<KnownDeviceRecord> KnownDevices => this.Set<KnownDeviceRecord>();

    public DbSet<SetupCodeRecord> SetupCodes => this.Set<SetupCodeRecord>();

    public DbSet<InvitationRecord> Invitations => this.Set<InvitationRecord>();

    public DbSet<AuditEventRecord> AuditEvents => this.Set<AuditEventRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OpsPilotDbContext).Assembly);
    }
}
