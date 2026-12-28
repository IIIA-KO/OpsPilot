using System.Net;

namespace OpsPilot.Infrastructure.Http;

internal interface IAddressPolicy
{
    bool Allows(string host, IPAddress address);
}
