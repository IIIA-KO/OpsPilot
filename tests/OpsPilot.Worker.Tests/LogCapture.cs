using System.Text;

namespace OpsPilot.Worker.Tests;

internal sealed class LogCapture : TextWriter
{
    private readonly StringBuilder _text = new();
    private readonly Lock _gate = new();

    public override Encoding Encoding => Encoding.UTF8;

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

    public override void Write(string? value)
    {
        lock (this._gate)
        {
            this._text.Append(value);
        }
    }

    public bool Contains(string value) => this.Text.Contains(value, StringComparison.Ordinal);
}
