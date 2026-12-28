using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Jobs;

// A run is present only for the job that analyzes a completed investigation again.
public sealed record JobSubject(Investigation Investigation, AnalysisRun? Run = null);
