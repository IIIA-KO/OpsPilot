using Microsoft.Extensions.DependencyInjection;

namespace OpsPilot.Infrastructure.Tests;

public sealed class TimeProviderTests
{
    [Fact]
    public void Persistence_ShouldReplaceTimeProvider_WhenHostRegisteredOneFirst()
    {
        using ServiceProvider services = new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddPersistence()
            .BuildServiceProvider();

        Assert.IsType<MicrosecondTimeProvider>(services.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public void GetUtcNow_ShouldReturnWholeMicroseconds()
    {
        var provider = new MicrosecondTimeProvider();

        for (int sample = 0; sample < 100; sample++)
        {
            Assert.Equal(0, provider.GetUtcNow().Ticks % TimeSpan.TicksPerMicrosecond);
        }
    }
}
