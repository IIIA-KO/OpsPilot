using OpsPilot.Application.Security;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace OpsPilot.Hosting.Logging;

internal static class LoggingExtensions
{
    private const string RedactionPatternsKey = "Security:Redaction:AdditionalPatterns";

    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureLogging()
        {
            builder.Services.AddSingleton(services => CreateRedactor(services.GetRequiredService<IConfiguration>()));
            builder.Services.AddSerilog((services, configuration) =>
                configuration.WriteRedactedJson(services.GetRequiredService<SensitiveDataRedactor>(), Console.Out));

            return builder;
        }
    }

    extension(LoggerConfiguration configuration)
    {
        public LoggerConfiguration WriteRedactedJson(SensitiveDataRedactor redactor, TextWriter output) =>
            configuration
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                .Enrich.FromLogContext()
                .WriteTo.Sink(new RedactingTextWriterSink(new RenderedCompactJsonFormatter(), redactor, output));
    }

    private static SensitiveDataRedactor CreateRedactor(IConfiguration configuration)
    {
        string[] patterns = configuration.GetSection(RedactionPatternsKey).Get<string[]>() ?? [];

        try
        {
            return new SensitiveDataRedactor(patterns);
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException($"{RedactionPatternsKey} contains an invalid regular expression.");
        }
    }
}
