using Microsoft.Extensions.Logging;
using OpsPilot.Application.Analysis;
using OpsPilot.Infrastructure.AI;

namespace OpsPilot.AI.Tests.Evaluation;

internal sealed class RecordingLogger : ILogger<InvestigationAnalyzer>, ILogger<AIHttpClient>
{
    public List<string> Lines { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        this.Lines.Add(formatter(state, exception));
}
