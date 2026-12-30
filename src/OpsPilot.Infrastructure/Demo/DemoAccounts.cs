using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Accounts;
using OpsPilot.Infrastructure.Http;
using OpsPilot.Infrastructure.Persistence;

namespace OpsPilot.Infrastructure.Demo;

internal sealed class DemoAccounts : IDemoAccounts
{
    // 96 bytes are 128 characters, which satisfies the longest minimum length an operator can set.
    private const int PasswordBytes = 96;

    private readonly OpsPilotDbContext _context;
    private readonly AccountProvisioning _provisioning;
    private readonly AccountWriter _accounts;
    private readonly MembershipWriter _memberships;
    private readonly IAuditWriter _audit;
    private readonly IDemoStore _store;
    private readonly ILookupNormalizer _normalizer;
    private readonly DemoOptions _options;
    private readonly EndpointOptions _endpoints;

    public DemoAccounts(
        OpsPilotDbContext context,
        AccountProvisioning provisioning,
        AccountWriter accounts,
        MembershipWriter memberships,
        IAuditWriter audit,
        IDemoStore store,
        ILookupNormalizer normalizer,
        DemoOptions options,
        IOptions<EndpointOptions> endpoints
    )
    {
        this._context = context;
        this._provisioning = provisioning;
        this._accounts = accounts;
        this._memberships = memberships;
        this._audit = audit;
        this._store = store;
        this._normalizer = normalizer;
        this._options = options;
        this._endpoints = endpoints.Value;
    }

    public async Task<Result<DemoWorkspaceOwner>> EnsureAsync(CancellationToken cancellationToken)
    {
        if (this._context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The demo accounts are created inside a transaction.");
        }

        // The validation of an integration refuses IP addresses only; an unlisted name would fail at the first query.
        if (this._options.IsLive
            && (!this.IsListed(this._options.PrometheusUrl) || !this.IsListed(this._options.LokiUrl)))
        {
            return DemoErrors.HostNotAllowed;
        }

        if (await this._context.Workspaces.AnyAsync(x => x.Slug != DemoIdentity.WorkspaceSlug, cancellationToken))
        {
            return DemoErrors.OtherWorkspaces;
        }

        if (!await this._context.Workspaces.AnyAsync(cancellationToken))
        {
            Result<ProvisionedAccount> created = await this._provisioning.AddOwnerAsync(
                new NewOwner(
                    DemoIdentity.OperatorEmail,
                    DemoIdentity.OperatorName,
                    RandomPassword(),
                    DemoIdentity.WorkspaceName,
                    DemoIdentity.WorkspaceSlug
                ),
                cancellationToken
            );
            if (created is Error ownerError)
            {
                return ownerError;
            }
        }

        if (await this._store.FindOperatorAsync(cancellationToken) is not { } owner)
        {
            return DemoErrors.AccountMismatch;
        }

        string visitorEmail = this._normalizer.NormalizeEmail(DemoIdentity.VisitorEmail)!;
        if (!await this._context.Users.AnyAsync(x => x.NormalizedEmail == visitorEmail, cancellationToken))
        {
            Result<Guid> visitor = await this._accounts.CreateAsync(
                DemoIdentity.VisitorEmail,
                DemoIdentity.VisitorName,
                RandomPassword(),
                cancellationToken
            );
            if (visitor is not Guid visitorId)
            {
                return (Error)visitor.Value!;
            }

            this._audit.Add(new AuditEntry(AuditActorType.System, "Account.Created", AuditOutcome.Success)
            {
                ResourceType = "User",
                ResourceId = visitorId,
            });
            this._memberships.Add(visitorId, owner.WorkspaceId, WorkspaceRole.Member, MembershipActor.System);
            await this._context.SaveChangesAsync(cancellationToken);
        }

        return await this._store.FindVisitorAsync(cancellationToken) is null ? DemoErrors.AccountMismatch : owner;
    }

    private bool IsListed(string url) =>
        this._endpoints.AllowedHosts
            .Select(x => x.TrimEnd('.'))
            .Contains(new Uri(url, UriKind.Absolute).Host, StringComparer.OrdinalIgnoreCase);

    private static string RandomPassword() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(PasswordBytes));
}
