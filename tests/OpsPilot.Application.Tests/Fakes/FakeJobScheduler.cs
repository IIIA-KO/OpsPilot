using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FakeJobScheduler : IInvestigationJobScheduler
{
    public List<(Investigation Investigation, Guid InitiatedByUserId, JobType Type, Guid? AIProviderId)> Scheduled { get; } = [];

    public Guid Schedule(Investigation investigation, Guid initiatedByUserId, JobType type, Guid? aiProviderId = null)
    {
        this.Scheduled.Add((investigation, initiatedByUserId, type, aiProviderId));

        return Guid.NewGuid();
    }

    public Task<bool> HasActiveJobAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        Task.FromResult(this.Scheduled.Any(x => x.Investigation.Id == investigationId));
}
