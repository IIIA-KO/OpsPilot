using OpsPilot.Application.Security;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace OpsPilot.Api.Logging;

internal static class LoggingExtensions
{
    extension(LoggerConfiguration configuration)
    {
        public LoggerConfiguration WriteRedactedJson(SensitiveDataRedactor redactor, TextWriter output) =>
            configuration
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                .Enrich.FromLogContext()
                .WriteTo.Sink(new RedactingTextWriterSink(new RenderedCompactJsonFormatter(), redactor, output));
    }
}
