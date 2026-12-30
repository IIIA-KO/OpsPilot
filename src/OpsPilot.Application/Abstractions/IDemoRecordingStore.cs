using OpsPilot.Application.Demo;
using OpsPilot.Domain;

namespace OpsPilot.Application.Abstractions;

public interface IDemoRecordingStore
{
    // The newest finished investigation of the incident, as the content of a recording file.
    Task<Result<string>> ExportAsync(DemoIncident incident, CancellationToken cancellationToken);

    // Needs the transaction of IDemoStore.ExclusivelyAsync. Replaces what an earlier import left.
    Task<Result<int>> ImportAsync(CancellationToken cancellationToken);
}
