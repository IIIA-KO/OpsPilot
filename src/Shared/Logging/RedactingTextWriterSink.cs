using System.Globalization;
using System.Text.RegularExpressions;
using OpsPilot.Application.Security;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting;

namespace OpsPilot.Hosting.Logging;

internal sealed class RedactingTextWriterSink : ILogEventSink
{
    private static readonly ScalarValue MaskedValue = new(SensitiveDataRedactor.Mask);

    private readonly ITextFormatter _formatter;
    private readonly SensitiveDataRedactor _redactor;
    private readonly TextWriter _output;
    private readonly Lock _sync = new();

    public RedactingTextWriterSink(ITextFormatter formatter, SensitiveDataRedactor redactor, TextWriter output)
    {
        this._formatter = formatter;
        this._redactor = redactor;
        this._output = output;
    }

    public void Emit(LogEvent logEvent)
    {
        string line;
        try
        {
            using var buffer = new StringWriter(CultureInfo.InvariantCulture);
            this._formatter.Format(this.MaskSensitiveProperties(logEvent), buffer);
            line = this._redactor.Redact(buffer.ToString());
        }
        catch (RegexMatchTimeoutException)
        {
            line = RedactionFailedLine(logEvent);
        }

        lock (this._sync)
        {
            this._output.Write(line);
            this._output.Flush();
        }
    }

    private LogEvent MaskSensitiveProperties(LogEvent logEvent)
    {
        if (!logEvent.Properties.Keys.Any(this._redactor.IsSensitiveName))
        {
            return logEvent;
        }

        return new LogEvent(
            logEvent.Timestamp,
            logEvent.Level,
            logEvent.Exception,
            logEvent.MessageTemplate,
            logEvent.Properties.Select(property => new LogEventProperty(
                property.Key,
                this._redactor.IsSensitiveName(property.Key) ? MaskedValue : property.Value
            )),
            logEvent.TraceId ?? default,
            logEvent.SpanId ?? default
        );
    }

    private static string RedactionFailedLine(LogEvent logEvent) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{{\"@t\":\"{logEvent.Timestamp.UtcDateTime:O}\",\"@m\":\"Log event dropped: redaction timed out.\",\"@l\":\"{logEvent.Level}\"}}{Environment.NewLine}"
        );
}
