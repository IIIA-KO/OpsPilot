using OpsPilot.Domain;

namespace OpsPilot.Application.Abstractions;

public interface IApiKeyProtector
{
    Result<ProtectedCredentials> Protect(CredentialOwner owner, string apiKey);

    Result<string> Unprotect(CredentialOwner owner, ProtectedCredentials apiKey);
}
