using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Domain.Tests;

public sealed class WorkspaceSlugTests
{
    [Theory]
    [InlineData("Platform Team", "platform-team")]
    [InlineData("  Crème & Brûlée!  ", "creme-brulee")]
    [InlineData("Команда", "")]
    public void FromName_ShouldKeepOnlyAsciiLettersDigitsAndSingleHyphens(string name, string slug)
    {
        Assert.Equal(slug, WorkspaceSlug.FromName(name));
    }

    [Fact]
    public void FromName_ShouldStayValid_WhenNameIsCutAtAHyphen()
    {
        string slug = WorkspaceSlug.FromName(new string('a', 99) + " tail");

        Assert.Equal(new string('a', 99), slug);
        Assert.True(WorkspaceSlug.IsValid(slug));
    }

    [Theory]
    [InlineData("platform-2", true)]
    [InlineData("", false)]
    [InlineData("-a", false)]
    [InlineData("a-", false)]
    [InlineData("a--b", false)]
    [InlineData("A", false)]
    [InlineData("a b", false)]
    [InlineData("é", false)]
    public void IsValid_ShouldAcceptOnlyUrlFriendlySlugs(string slug, bool valid)
    {
        Assert.Equal(valid, WorkspaceSlug.IsValid(slug));
    }
}
