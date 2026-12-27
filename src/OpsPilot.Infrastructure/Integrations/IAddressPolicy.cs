using System.Net;

namespace OpsPilot.Infrastructure.Integrations;

internal interface IAddressPolicy
{
    bool Allows(string host, IPAddress address);
}
