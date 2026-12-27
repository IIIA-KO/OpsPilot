using OpsPilot.DemoTelemetry;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<DemoMetrics>();
builder.Services.AddHttpClient<LokiWriter>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Loki:Address"] ?? "http://loki:3100");
    client.Timeout = TimeSpan.FromSeconds(5);
}).RemoveAllLoggers();
builder.Services.AddHostedService<TrafficGenerator>();

WebApplication app = builder.Build();
app.MapGet("/metrics", (DemoMetrics metrics) => Results.Text(metrics.Write(), "text/plain; version=0.0.4"));
app.MapGet("/health", () => Results.Ok());
await app.RunAsync();
