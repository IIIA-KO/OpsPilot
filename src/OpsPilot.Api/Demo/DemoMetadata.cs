using Microsoft.Extensions.Options;
using OpsPilot.Application.Demo;

namespace OpsPilot.Api.Demo;

// Without it, the public demo refuses every endpoint that changes something.
internal sealed class AllowedInDemo;

internal sealed class RefusedInDemo;

internal static class DemoMetadata
{
    extension<TBuilder>(TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        public TBuilder AllowInDemo() => builder.WithMetadata(new AllowedInDemo());

        public TBuilder RefuseInDemo() => builder.WithMetadata(new RefusedInDemo());
    }

    extension(IEndpointRouteBuilder app)
    {
        public bool IsDemo => app.ServiceProvider.GetRequiredService<IOptions<DemoOptions>>().Value.Enabled;
    }
}
