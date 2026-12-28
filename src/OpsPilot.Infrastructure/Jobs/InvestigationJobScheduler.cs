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

    public void Schedule(Investigation investigation, Guid initiatedByUserId, JobType type)
    {
        ArgumentNullException.ThrowIfNull(investigation);

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        this._context.Jobs.Add(new BackgroundJob
        {
            Id = Guid.CreateVersion7(now),
            WorkspaceId = investigation.WorkspaceId,
            InvestigationId = investigation.Id,
            InitiatedByUserId = initiatedByUserId,
            JobType = type,
            Status = BackgroundJobStatus.Pending,
            MaxAttempts = type == JobType.AnalyzeInvestigation
                ? this._options.AnalysisMaximumAttempts
                : this._options.MaximumAttempts,
            AvailableAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        });
    }
}
