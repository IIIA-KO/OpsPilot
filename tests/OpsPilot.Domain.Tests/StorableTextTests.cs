namespace OpsPilot.Domain.Tests;

public sealed class StorableTextTests
{
    [Fact]
    public void Cut_ShouldRemoveNulCharactersAndNeverSplitSurrogatePair()
    {
        Assert.Equal("ab", StorableText.Cut("a\0b", 10));
        Assert.Equal("ab", StorableText.Cut("ab\U0001F600", 3));
        Assert.Equal("ab\U0001F600", StorableText.Cut("ab\U0001F600c", 4));
        Assert.Equal("", StorableText.Cut("ab", 0));
    }
}
