using OpsPilot.Application.Abstractions;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FakeAuditWriter : IAuditWriter
{
    public List<AuditEntry> Entries { get; } = [];

    public void Add(AuditEntry entry)
    {
        this.Entries.Add(entry);
    }
}
