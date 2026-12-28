using OpsPilot.Application.Jobs;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Abstractions;

public interface IInvestigationJobScheduler
{
    void Schedule(Investigation investigation, Guid initiatedByUserId, JobType type);
}
