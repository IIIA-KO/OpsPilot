using System.Reflection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace OpsPilot.Api.Endpoints;

internal static class EndpointExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddEndpoints(Assembly assembly)
        {
            ServiceDescriptor[] serviceDescriptors =
            [
                .. assembly
                    .GetTypes()
                    .Where(type => type is { IsAbstract: false, IsInterface: false } && type.IsAssignableTo(typeof(IEndpoint)))
                    .Select(type => ServiceDescriptor.Transient(typeof(IEndpoint), type)),
            ];

            services.TryAddEnumerable(serviceDescriptors);

            return services;
        }
    }

    extension(WebApplication app)
    {
        public IApplicationBuilder MapEndpoints(RouteGroupBuilder? routeGroupBuilder = null)
        {
            IEndpointRouteBuilder builder = routeGroupBuilder is null ? app : routeGroupBuilder;

            foreach (IEndpoint endpoint in app.Services.GetRequiredService<IEnumerable<IEndpoint>>())
            {
                endpoint.MapEndpoint(builder);
            }

            return app;
        }
    }
}
