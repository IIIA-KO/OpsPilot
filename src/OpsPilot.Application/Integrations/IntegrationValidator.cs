using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Integrations;

public sealed record ValidConfiguration(IntegrationEndpoint Endpoint, IntegrationSettings Settings);

public sealed class IntegrationValidator
{
    private readonly IEndpointPolicy _policy;
    private readonly IntegrationLimits _limits;

    public IntegrationValidator(IEndpointPolicy policy, IntegrationLimits limits)
    {
        this._policy = policy;
        this._limits = limits;
    }

    public Result<ValidConfiguration> Validate(
        string? name,
        ConfigurationInput? configuration,
        CredentialsInput? credentials
    )
    {
        List<Error> errors = [];
        if (Integration.ValidateName(name) is Error nameError)
        {
            errors.Add(nameError);
        }

        if (credentials is { IsNone: false } && credentials.Validate() is Error credentialsError)
        {
            errors.Add(credentialsError);
        }

        Result<IntegrationSettings> settings = IntegrationSettings.Create(
            configuration?.TimeoutSeconds,
            configuration?.ServiceLabel,
            this._limits.DefaultTimeoutSeconds,
            this._limits.MaximumTimeoutSeconds
        );
        if (settings is Error settingsError)
        {
            errors.AddRange(settingsError is ValidationError several ? several.Errors : [settingsError]);
        }

        Result<IntegrationEndpoint> endpoint = IntegrationEndpoint.Create(configuration?.BaseUrl);
        if (endpoint is Error endpointError)
        {
            errors.Add(endpointError);
        }
        else if (endpoint is IntegrationEndpoint valid && !this._policy.AllowsConfiguration(valid))
        {
            errors.Add(IntegrationErrors.EndpointNotAllowed);
        }

        return errors.Count == 0
            && endpoint is IntegrationEndpoint validEndpoint
            && settings is IntegrationSettings validSettings
                ? new ValidConfiguration(validEndpoint, validSettings)
                : new ValidationError([.. errors]);
    }
}
