namespace OpsPilot.Infrastructure.Tests;

public abstract class DatabaseTest : IAsyncLifetime
{
    private TestHost? _host;

    internal TestHost Host => this._host!;

    public async ValueTask InitializeAsync()
    {
        this._host = await TestHost.CreateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (this._host is not null)
        {
            await this._host.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }
}
