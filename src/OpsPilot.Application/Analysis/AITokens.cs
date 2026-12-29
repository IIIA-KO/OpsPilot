namespace OpsPilot.Application.Analysis;

public sealed record AITokens(int? Input, int? Output)
{
    public AITokens Plus(int? input, int? output) => new(Sum(this.Input, input), Sum(this.Output, output));

    private static int? Sum(int? total, int? value) => value is null ? total : (total ?? 0) + value;
}
