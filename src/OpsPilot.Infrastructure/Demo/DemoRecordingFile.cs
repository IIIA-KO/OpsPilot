using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpsPilot.Application.Demo;

namespace OpsPilot.Infrastructure.Demo;

// Tables holds the stored rows of the investigation, by table name.
internal sealed record DemoRecordingFile(
    int Format,
    DemoIncident Incident,
    Guid InvestigationId,
    string Model,
    DateTimeOffset RecordedAt,
    JsonObject Tables
)
{
    private const int CurrentFormat = 1;

    // The files are read by people in reviews, and never become part of a page as they are.
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static string Write(DemoIncident incident, Guid investigationId, string model, DateTimeOffset recordedAt, JsonObject tables) =>
        JsonSerializer.Serialize(
            new DemoRecordingFile(CurrentFormat, incident, investigationId, model, recordedAt, tables),
            Options
        );

    public static DemoRecordingFile Read(Stream content)
    {
        DemoRecordingFile file = JsonSerializer.Deserialize<DemoRecordingFile>(content, Options)!;

        return file.Format == CurrentFormat
            ? file
            : throw new InvalidDataException($"The recording of '{file.Incident.Id}' has the unknown format {file.Format}.");
    }
}
