using OpsPilot.Domain.Investigations;

namespace OpsPilot.Domain.Tests.Investigations;

public sealed class InvestigationTransitionsTests
{
    private static readonly HashSet<(InvestigationStatus From, InvestigationStatus To)> Allowed =
    [
        (InvestigationStatus.Draft, InvestigationStatus.Queued),
        (InvestigationStatus.Draft, InvestigationStatus.Cancelled),
        (InvestigationStatus.Queued, InvestigationStatus.CollectingEvidence),
        (InvestigationStatus.Queued, InvestigationStatus.Failed),
        (InvestigationStatus.Queued, InvestigationStatus.Cancelled),
        (InvestigationStatus.CollectingEvidence, InvestigationStatus.Analyzing),
        (InvestigationStatus.CollectingEvidence, InvestigationStatus.Failed),
        (InvestigationStatus.CollectingEvidence, InvestigationStatus.Cancelled),
        (InvestigationStatus.Analyzing, InvestigationStatus.Completed),
        (InvestigationStatus.Analyzing, InvestigationStatus.Failed),
        (InvestigationStatus.Analyzing, InvestigationStatus.Cancelled),
        (InvestigationStatus.Failed, InvestigationStatus.Queued),
    ];

    public static TheoryData<InvestigationStatus, InvestigationStatus> AllPairs()
    {
        var data = new TheoryData<InvestigationStatus, InvestigationStatus>();
        foreach (InvestigationStatus from in Enum.GetValues<InvestigationStatus>())
        {
            foreach (InvestigationStatus to in Enum.GetValues<InvestigationStatus>())
            {
                data.Add(from, to);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void IsAllowed_ShouldMatchDataModelLifecycle(InvestigationStatus from, InvestigationStatus to)
    {
        Assert.Equal(Allowed.Contains((from, to)), InvestigationTransitions.IsAllowed(from, to));
    }

    [Fact]
    public void IsAllowed_ShouldBeTestedForEveryStatusPair()
    {
        Assert.Equal(49, AllPairs().Count);
    }
}
