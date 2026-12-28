namespace OpsPilot.Application.Analysis.ListAnalysisResults;

public sealed record AnalysisResultList(int? MainVersion, IReadOnlyList<AnalysisDetails> Items);
