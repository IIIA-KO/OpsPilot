using OpsPilot.Domain.Evidence;

namespace OpsPilot.Domain.Tests.Evidence;

public sealed class EvidenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 14, 30, 0, TimeSpan.Zero);

    private static readonly EvidenceCollectionKey Key =
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), EvidenceSignal.ErrorLogs, "Loki", Guid.NewGuid());

    [Fact]
    public void Item_ShouldKeepUnknownEventTimeAndHashItsContent()
    {
        EvidenceItem first = Item("{\"a\":1}");
        EvidenceItem same = Item("{\"a\":1}");
        EvidenceItem other = Item("{\"a\":2}");

        Assert.Null(first.EventTimestamp);
        Assert.Equal(Now, first.CollectedAt);
        Assert.Equal(first.ContentHash, same.ContentHash);
        Assert.NotEqual(first.Id, same.Id);
        Assert.NotEqual(first.ContentHash, other.ContentHash);
    }

    [Theory]
    [InlineData(2, 0, false, CollectionOutcome.Collected)]
    [InlineData(0, 1, false, CollectionOutcome.Collected)]
    [InlineData(0, 0, true, CollectionOutcome.Collected)]
    [InlineData(0, 0, false, CollectionOutcome.NoData)]
    public void Collection_ShouldSayNoDataOnlyWhenTheSourceReturnedNothing(
        int items,
        int withheld,
        bool truncated,
        CollectionOutcome expected
    )
    {
        Assert.Equal(expected, EvidenceCollection.Finished(Key, "query", items, withheld, truncated, Now).Outcome);
    }

    [Fact]
    public void Collection_ShouldKeepTheErrorOfAFailure()
    {
        var collection = EvidenceCollection.Failed(Key, Error.Problem("Some.Code", "Some text"), Now);

        Assert.Equal(CollectionOutcome.Failed, collection.Outcome);
        Assert.Equal("Some.Code", collection.ErrorCode);
        Assert.Equal("Some text", collection.ErrorMessage);
        Assert.Equal(Key.JobId, collection.JobId);
    }

    private static EvidenceItem Item(string content) =>
        new(Key.WorkspaceId, Key.InvestigationId, null, EvidenceType.Context, null, "Test", null, content, null, Now);
}
