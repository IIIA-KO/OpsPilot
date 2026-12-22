using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FakeJobScheduler : IInvestigationJobScheduler
{
    public List<(Investigation Investigation, Guid InitiatedByUserId)> Scheduled { get; } = [];

    public void Schedule(Investigation investigation, Guid initiatedByUserId)
    {
        this.Scheduled.Add((investigation, initiatedByUserId));
    }
}
