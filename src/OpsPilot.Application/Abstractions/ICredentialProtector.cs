using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Abstractions;

public interface ICredentialProtector
{
    Result<ProtectedCredentials> Protect(CredentialOwner owner, IntegrationCredentials credentials);

    Result<IntegrationCredentials> Unprotect(CredentialOwner owner, ProtectedCredentials credentials);
}

public sealed record CredentialOwner(Guid WorkspaceId, Guid IntegrationId, string BaseUrl);
