using OpsPilot.Application.Demo;

namespace OpsPilot.Application.Abstractions;

public interface IDemoRecordings
{
    IReadOnlyList<DemoRecording> List { get; }
}
