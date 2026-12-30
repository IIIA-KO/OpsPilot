using System.Reflection;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;

namespace OpsPilot.Infrastructure.Demo;

internal sealed class DemoRecordings : IDemoRecordings
{
    private const string Prefix = "demo-recordings/";

    private readonly Lazy<IReadOnlyList<DemoRecordingFile>> _files;
    private readonly Lazy<IReadOnlyList<DemoRecording>> _list;

    public DemoRecordings()
    {
        this._files = new(() => Load());
        this._list = new(() =>
        [
            .. this.Files.Select(x => new DemoRecording(x.Incident, x.InvestigationId, x.Model, x.RecordedAt)),
        ]);
    }

    public IReadOnlyList<DemoRecording> List => this._list.Value;

    public IReadOnlyList<DemoRecordingFile> Files => this._files.Value;

    private static List<DemoRecordingFile> Load()
    {
        Assembly assembly = typeof(DemoRecordings).Assembly;
        List<DemoRecordingFile> recordings = [];
        foreach (string name in assembly.GetManifestResourceNames()
            .Where(x => x.StartsWith(Prefix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal))
        {
            using Stream content = assembly.GetManifestResourceStream(name)!;
            recordings.Add(DemoRecordingFile.Read(content));
        }

        return recordings;
    }
}
