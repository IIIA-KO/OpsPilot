using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Persistence;

namespace OpsPilot.Infrastructure.Jobs;

internal sealed class InvestigationJobScheduler : IInvestigationJobScheduler
{
    private readonly OpsPilotDbContext _context;
    private readonly JobOptions _options;
    private readonly TimeProvider _timeProvider;

    public InvestigationJobScheduler(OpsPilotDbContext context, JobOptions options, TimeProvider timeProvider)
    {
        this._context = context;
        this._options = options;
        this._timeProvider = timeProvider;
    }

    public Guid Schedule(Investigation investigation, Guid initiatedByUserId, JobType type, Guid? aiProviderId = null)
    {
        ArgumentNullException.ThrowIfNull(investigation);

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        var job = new BackgroundJob
        {
            Id = Guid.CreateVersion7(now),
            WorkspaceId = investigation.WorkspaceId,
            InvestigationId = investigation.Id,
            InitiatedByUserId = initiatedByUserId,
            JobType = type,
            AIProviderId = aiProviderId,
            Status = BackgroundJobStatus.Pending,
            MaxAttempts = type == JobType.RunInvestigation
                ? this._options.MaximumAttempts
                : this._options.AnalysisMaximumAttempts,
            AvailableAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        };
        this._context.Jobs.Add(job);
        if (type == JobType.ReanalyzeInvestigation)
        {
            // Nothing else writes the investigation, and without this the cleanup of evidence could run at the same time.
            this._context.Entry(investigation).Property(x => x.UpdatedAt).IsModified = true;
        }

        return job.Id;
    }

    public Task<bool> HasActiveJobAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken)
    {
        return this._context.Jobs.AnyAsync(
            x => x.WorkspaceId == workspaceId
                && x.InvestigationId == investigationId
                && (x.Status == BackgroundJobStatus.Pending || x.Status == BackgroundJobStatus.Processing),
            cancellationToken
        );
    }
}
