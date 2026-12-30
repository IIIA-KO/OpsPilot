using OpsPilot.DemoTelemetry;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
// Prometheus asks every few seconds; a console line for each request would bury the start and end of an incident.
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Services.AddOptions<IncidentOptions>()
    .Bind(builder.Configuration.GetSection(IncidentOptions.Section))
    .Validate(x => x.IsValid(), "A value in the Incidents section is out of range, or ReadySeconds is above DurationSeconds.")
    .ValidateOnStart();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<DemoMetrics>();
builder.Services.AddSingleton<RecentActivity>();
builder.Services.AddSingleton<IncidentController>();
builder.Services.AddHttpClient<LokiWriter>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Loki:Address"] ?? "http://loki:3100");
    client.Timeout = TimeSpan.FromSeconds(5);
}).RemoveAllLoggers();
builder.Services.AddHostedService<TrafficLoop>();

WebApplication app = builder.Build();
app.MapGet("/metrics", (DemoMetrics metrics) => Results.Text(metrics.Write(), "text/plain; version=0.0.4"));
app.MapGet("/health", () => Results.Ok());
app.MapGet("/incidents", (IncidentController incidents, RecentActivity activity, TimeProvider time) =>
    Results.Ok(DemoState.Read(incidents, activity, time)));
app.MapPost(
    "/incidents/{id}/start",
    (string id, IncidentController incidents, RecentActivity activity, TimeProvider time) =>
        incidents.Start(id) switch
        {
            StartResult.UnknownIncident => Results.NotFound(),
            StartResult.Busy => Results.Conflict(),
            _ => Results.Ok(DemoState.Read(incidents, activity, time)),
        }
);
app.MapPost("/incidents/stop", (IncidentController incidents) =>
{
    incidents.Stop();
    return Results.NoContent();
});
await app.RunAsync();
