using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Domain.Tests.RcaDocuments;

public sealed class RcaDocumentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Author = Guid.CreateVersion7();
    private static readonly Guid Approver = Guid.CreateVersion7();

    [Fact]
    public void Approve_ShouldNameTheApprover()
    {
        RcaDocument document = Document();

        Assert.IsType<Success>(document.Approve(1, Approver, Now).Value);

        Assert.Equal((RcaDocumentStatus.Approved, 2), (document.Status, document.Revision));
        Assert.Equal((Approver, Now), (document.ApprovedByUserId, document.ApprovedAt));
    }

    [Fact]
    public void Approve_ShouldBeRefused_WhenAnotherRevisionWasRead()
    {
        RcaDocument document = Document();
        document.Edit(Sections("changed"), 1, Author, Now);

        Assert.Equal(RcaDocumentErrors.Changed, document.Approve(1, Approver, Now).Value);
        Assert.Equal(RcaDocumentStatus.Draft, document.Status);
    }

    [Fact]
    public void Edit_ShouldRemoveTheApproval()
    {
        RcaDocument document = Document();
        document.Approve(1, Approver, Now);

        Assert.IsType<Success>(document.Edit(Sections("changed"), 2, Author, Now).Value);

        Assert.Equal((RcaDocumentStatus.Draft, 3), (document.Status, document.Revision));
        Assert.Null(document.ApprovedByUserId);
        Assert.Null(document.ApprovedAt);
    }

    [Fact]
    public void StartAgain_ShouldReplaceTheTextAndRemoveTheApproval()
    {
        RcaDocument document = Document();
        document.Approve(1, Approver, Now);

        Assert.IsType<Success>(document.StartAgain(3, Sections("new"), 2, Author, Now).Value);

        Assert.Equal((RcaDocumentStatus.Draft, 3, 3), (document.Status, document.Revision, document.ResultVersion));
        Assert.Equal("new", document.Sections.Problem);
        Assert.Null(document.ApprovedByUserId);
    }

    [Fact]
    public void StartAgain_ShouldBeRefused_WhenAnotherRevisionWasRead()
    {
        RcaDocument document = Document();
        document.Edit(Sections("changed"), 1, Author, Now);

        Assert.Equal(RcaDocumentErrors.Changed, document.StartAgain(3, Sections("new"), 1, Author, Now).Value);
        Assert.Equal(("changed", 1), (document.Sections.Problem, document.ResultVersion));
    }

    [Fact]
    public void Edit_ShouldKeepTheApproval_WhenNothingChanged()
    {
        RcaDocument document = Document();
        document.Approve(1, Approver, Now);

        document.Edit(Sections("first"), 2, Author, Now);

        Assert.Equal((RcaDocumentStatus.Approved, 2), (document.Status, document.Revision));
    }

    [Fact]
    public void Edit_ShouldBeRefused_WhenTheDocumentWasApprovedMeanwhile()
    {
        RcaDocument document = Document();
        document.Approve(1, Approver, Now);

        Assert.Equal(RcaDocumentErrors.Changed, document.Edit(Sections("changed"), 1, Author, Now).Value);
        Assert.Equal(RcaDocumentStatus.Approved, document.Status);
    }

    [Fact]
    public void Sections_ShouldBeTrimmedWithOneKindOfLineEnding()
    {
        Assert.Equal("a\nb", Sections("  a\r\nb \n").Problem);
        Assert.Equal(string.Empty, Sections("a").Impact);
    }

    [Theory]
    [InlineData(RcaSections.SectionMaxLength + 1, 'x', "RcaDocuments.SectionTooLong")]
    [InlineData(1, '\0', "RcaDocuments.InvalidText")]
    public void Sections_ShouldBeRefused_WhenTooLongOrNotStorable(int length, char character, string code)
    {
        ValidationError error = Assert.IsType<ValidationError>(Create(new string(character, length)).Value);

        Assert.Equal(code, Assert.Single(error.Errors).Code);
    }

    private static RcaDocument Document() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, Sections("first"), Author, Now);

    private static RcaSections Sections(string problem) => Assert.IsType<RcaSections>(Create(problem).Value);

    private static Result<RcaSections> Create(string problem) =>
        RcaSections.Create(problem, null, null, null, null, null, null, null);
}
