using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Jobs;
using OpsPilot.Infrastructure.Accounts;
using OpsPilot.Infrastructure.Jobs;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure;

public static class PersistenceExtensions
{
    private const string ReadyTag = "ready";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddPersistence()
        {
            services.AddOptions<PersistenceOptions>()
                .Configure<IServiceProvider>((options, provider) => options.ConnectionString ??=
                    provider.GetService<IConfiguration>()?.GetConnectionString(PersistenceOptions.ConnectionStringName))
                .Validate(
                    options => !string.IsNullOrWhiteSpace(options.ConnectionString),
                    $"ConnectionStrings:{PersistenceOptions.ConnectionStringName} is required."
                )
                .Validate(
                    options => string.IsNullOrWhiteSpace(options.ConnectionString) || IsConnectionString(options.ConnectionString),
                    $"ConnectionStrings:{PersistenceOptions.ConnectionStringName} is not a valid connection string."
                )
                .ValidateOnStart();

            services.AddDbContext<OpsPilotDbContext>((provider, options) => DbContextSetup.Configure(
                options,
                provider.GetRequiredService<IOptions<PersistenceOptions>>().Value.ConnectionString!
            ));

            services.Replace(ServiceDescriptor.Singleton<TimeProvider, MicrosecondTimeProvider>());
            services.TryAddSingleton(new JobOptions());
            services.TryAddSingleton<DatabaseMigrator>();
            services.TryAddScoped<IUnitOfWork, UnitOfWork>();
            services.TryAddScoped<IInvestigationRepository, InvestigationRepository>();
            services.TryAddScoped<IIntegrationRepository, IntegrationRepository>();
            services.TryAddScoped<IEvidenceRepository, EvidenceRepository>();
            services.TryAddScoped<IAnalysisRepository, AnalysisRepository>();
            services.TryAddScoped<IRcaDocumentRepository, RcaDocumentRepository>();
            services.TryAddScoped<IWorkspaceAISettings, WorkspaceAISettings>();
            services.TryAddScoped<IAIProviderRepository, AIProviderRepository>();
            services.TryAddScoped<IInvestigationJobScheduler, InvestigationJobScheduler>();
            services.TryAddScoped<IIdempotencyStore, IdempotencyStore>();
            services.TryAddScoped<IWorkspaceMembershipReader, WorkspaceMembershipReader>();
            services.TryAddScoped<IWorkspaceRepository, WorkspaceRepository>();
            services.TryAddScoped<IAuditEventReader, AuditEventReader>();
            services.TryAddScoped<IJobQueue, JobQueue>();
            services.AddAccounts();

            return services;
        }

        private void AddAccounts()
        {
            services.AddOptions<AccountPasswordOptions>()
                .Configure<IServiceProvider>((options, provider) =>
                    provider.GetService<IConfiguration>()?.GetSection(AccountPasswordOptions.SectionName).Bind(options))
                .Validate(
                    options => options.IsValid,
                    $"{AccountPasswordOptions.SectionName}:RequiredLength must be between 8 and 128."
                )
                .ValidateOnStart();
            services.AddIdentityCore<UserRecord>().AddEntityFrameworkStores<OpsPilotDbContext>();
            services.AddOptions<IdentityOptions>()
                .Configure<IOptions<AccountPasswordOptions>>((identity, password) =>
                {
                    identity.Password.RequiredLength = password.Value.RequiredLength;
                    identity.Password.RequiredUniqueChars = 1;
                    identity.Password.RequireDigit = false;
                    identity.Password.RequireLowercase = false;
                    identity.Password.RequireUppercase = false;
                    identity.Password.RequireNonAlphanumeric = false;
                    identity.User.RequireUniqueEmail = true;
                    // The username is the email address, which may hold characters the default list rejects.
                    identity.User.AllowedUserNameCharacters = string.Empty;
                });

            services.TryAddScoped<ISessionStore, SessionStore>();
            services.TryAddScoped<IAuditWriter, AuditWriter>();
            services.TryAddScoped<IAuditCleanup, AuditCleanup>();
            services.TryAddScoped<AccountWriter>();
            services.TryAddScoped<MembershipWriter>();
            services.TryAddScoped<IWorkspaceInvitations, WorkspaceInvitations>();
        }
    }

    extension(IServiceCollection services)
    {
        public IServiceCollection AddAccountAccess()
        {
            services.AddOptions<AccountLockoutOptions>()
                .Configure<IServiceProvider>((options, provider) =>
                    provider.GetService<IConfiguration>()?.GetSection(AccountLockoutOptions.SectionName).Bind(options))
                .Validate(
                    options => options.IsValid,
                    $"{AccountLockoutOptions.SectionName} needs MaxFailedAccessAttempts between 1 and 100, LockoutMinutes between 1 and 1440 and KnownDeviceDays between 1 and 365."
                )
                .ValidateOnStart();

            services.TryAddSingleton<DummyPasswordHash>();
            services.TryAddScoped<IWorkspaceMembers, WorkspaceMembers>();
            services.TryAddScoped<IAccountService, AccountService>();
            services.TryAddScoped<AccountProvisioning>();
            services.TryAddScoped<IWorkspaceSetup, WorkspaceSetup>();

            return services;
        }

        public IServiceCollection AddStartupMigration()
        {
            services.AddHostedService<StartupMigrationService>();

            return services;
        }

        public IServiceCollection AddAccountProvisioning()
        {
            services.TryAddScoped<AccountProvisioning>();
            services.TryAddScoped<IAccountProvisioning>(x => x.GetRequiredService<AccountProvisioning>());
            services.TryAddScoped<ISetupCodeIssuer, SetupCodeIssuer>();

            return services;
        }
    }

    extension(IHealthChecksBuilder builder)
    {
        public void AddDatabaseCheck()
        {
            builder.AddDbContextCheck<OpsPilotDbContext>("database", tags: [ReadyTag]);
            builder.AddDbContextCheck<OpsPilotDbContext>("migrations", tags: [ReadyTag], customTestQuery: IsMigratedAsync);
        }
    }

    private static async Task<bool> IsMigratedAsync(OpsPilotDbContext context, CancellationToken cancellationToken) =>
        await context.Database.CanConnectAsync(cancellationToken)
        && !(await context.Database.GetPendingMigrationsAsync(cancellationToken)).Any();

    private static bool IsConnectionString(string value)
    {
        try
        {
            _ = new NpgsqlConnectionStringBuilder(value);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
