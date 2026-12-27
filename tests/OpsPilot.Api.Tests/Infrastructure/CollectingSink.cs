using System.Text;
using Serilog.Core;
using Serilog.Events;

namespace OpsPilot.Api.Tests.Infrastructure;

// No redaction, so that the assertions test what the code logs and not what a filter removes.
internal sealed class CollectingSink : ILogEventSink
{
    private readonly StringBuilder _text = new();
    private readonly Lock _gate = new();

    public string Text
    {
        get
        {
            lock (this._gate)
            {
                return this._text.ToString();
            }
        }
    }

    public void Emit(LogEvent logEvent)
    {
        lock (this._gate)
        {
            this._text.AppendLine(logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture));
            foreach ((string name, LogEventPropertyValue value) in logEvent.Properties)
            {
                this._text.Append(name).Append('=').AppendLine(value.ToString());
            }

            this._text.AppendLine(logEvent.Exception?.ToString());
        }
    }
}
