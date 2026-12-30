using OpsPilot.Application.Demo;
using OpsPilot.Domain;

namespace OpsPilot.Application.Abstractions;

public interface IDemoIncidents
{
    Task<Result<DemoState>> GetStateAsync(CancellationToken cancellationToken);

    Task<Result<DemoState>> StartAsync(string incidentId, CancellationToken cancellationToken);
}
