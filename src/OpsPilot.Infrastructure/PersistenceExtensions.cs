using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Jobs;
using OpsPilot.Infrastructure.Jobs;
using OpsPilot.Infrastructure.Persistence;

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
            services.TryAddSingleton<DevelopmentDataSeeder>();
            services.TryAddScoped<IUnitOfWork, UnitOfWork>();
            services.TryAddScoped<IInvestigationRepository, InvestigationRepository>();
            services.TryAddScoped<IInvestigationJobScheduler, InvestigationJobScheduler>();
            services.TryAddScoped<IIdempotencyStore, IdempotencyStore>();
            services.TryAddScoped<IWorkspaceMembershipReader, WorkspaceMembershipReader>();
            services.TryAddScoped<IJobQueue, JobQueue>();

            return services;
        }
    }

    extension(IHealthChecksBuilder builder)
    {
        public void AddDatabaseCheck()
        {
            builder.AddDbContextCheck<OpsPilotDbContext>("database", tags: [ReadyTag]);
        }
    }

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
