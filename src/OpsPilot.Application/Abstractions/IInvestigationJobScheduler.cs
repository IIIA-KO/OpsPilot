using OpsPilot.Application.Jobs;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Abstractions;

public interface IInvestigationJobScheduler
{
    // Returns the ID of the new job. The provider belongs to the job, so that a later change does not redirect it.
    Guid Schedule(Investigation investigation, Guid initiatedByUserId, JobType type, Guid? aiProviderId = null);

    Task<bool> HasActiveJobAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken);
}
