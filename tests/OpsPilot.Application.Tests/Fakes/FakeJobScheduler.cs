using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FakeJobScheduler : IInvestigationJobScheduler
{
    public List<(Investigation Investigation, Guid InitiatedByUserId, JobType Type)> Scheduled { get; } = [];

    public void Schedule(Investigation investigation, Guid initiatedByUserId, JobType type)
    {
        this.Scheduled.Add((investigation, initiatedByUserId, type));
    }
}
