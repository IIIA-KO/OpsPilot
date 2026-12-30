using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application;
using OpsPilot.Application.Analysis;
using OpsPilot.Domain;
using OpsPilot.Infrastructure;
using OpsPilot.Integrations.Abstractions;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Assembly = System.Reflection.Assembly;

namespace OpsPilot.Architecture.Tests;

public sealed class DependencyRuleTests
{
    private static readonly Assembly Domain = DomainAssembly.Value;
    private static readonly Assembly Application = ApplicationAssembly.Value;
    private static readonly Assembly Infrastructure = InfrastructureAssembly.Value;
    private static readonly Assembly Api = Assembly.Load("OpsPilot.Api");
    private static readonly Assembly Worker = LoadWorker();
    private static readonly Assembly Contracts = typeof(IMetricsProvider).Assembly;
    private static readonly Assembly Prometheus = Assembly.Load("OpsPilot.Integrations.Prometheus");
    private static readonly Assembly Loki = Assembly.Load("OpsPilot.Integrations.Loki");
    private static readonly Assembly AIContracts = typeof(IAIProvider).Assembly;
    private static readonly Assembly Anthropic = Assembly.Load("OpsPilot.AI.Anthropic");
    private static readonly Assembly OpenAICompatible = Assembly.Load("OpsPilot.AI.OpenAICompatible");

    private static readonly string[] DatabaseAndIdentityPackages =
        ["Npgsql", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore.Identity"];

    private static readonly ArchUnitNET.Domain.Architecture Architecture =
        new ArchLoader().LoadAssemblies(
            Domain,
            Application,
            Infrastructure,
            Api,
            Worker,
            Contracts,
            Prometheus,
            Loki,
            AIContracts,
            Anthropic,
            OpenAICompatible
        ).Build();

    [Fact]
    public void DomainLayer_ShouldNotDependOnOtherLayers()
    {
        AssertNoDependency(Domain, Application, Infrastructure, Api, Worker);
    }

    [Fact]
    public void ApplicationLayer_ShouldNotDependOnOuterLayers()
    {
        AssertNoDependency(Application, Infrastructure, Api, Worker, Prometheus, Loki, Anthropic, OpenAICompatible);
    }

    [Fact]
    public void InfrastructureLayer_ShouldNotDependOnApiOrWorker()
    {
        AssertNoDependency(Infrastructure, Api, Worker);
    }

    [Fact]
    public void ApiAndWorker_ShouldNotDependOnEachOther()
    {
        // Both compile src/Shared, and ArchUnitNET takes same-named types for one type, so this checks references.
        Assert.DoesNotContain(Api.GetReferencedAssemblies(), reference => reference.Name == Worker.GetName().Name);
        Assert.DoesNotContain(Worker.GetReferencedAssemblies(), reference => reference.Name == Api.GetName().Name);
    }

    [Fact]
    public void ProductFeatures_ShouldNotDependOnTheDemo() =>
        Types().That().ResideInAssembly(Application).And().DoNotResideInNamespace("OpsPilot.Application.Demo")
            .And().DoNotResideInNamespace("OpsPilot.Application.Abstractions")
            .Should().NotDependOnAny(Types().That().ResideInNamespace("OpsPilot.Application.Demo"))
            .Check(Architecture);

    [Fact]
    public void Api_ShouldNotQueryProviders()
    {
        Types().That().ResideInAssembly(Api)
            .Should().NotDependOnAny(typeof(IMetricsProvider), typeof(ILogsProvider), typeof(IIntegrationHttpClient))
            .Check(Architecture);
        Types().That().ResideInAssembly(Api).And().DoNotResideInNamespace("OpsPilot.Hosting.AI")
            .Should().NotDependOnAny(
                Types().That().ResideInAssembly(Anthropic).Or().ResideInAssembly(OpenAICompatible)
                    .Or().Are(typeof(IAIProvider), typeof(IAIHttpClient), typeof(IAIProviderFactory), typeof(InvestigationAnalyzer)))
            .Check(Architecture);
        Types().That().ResideInAssembly(Api).And().DoNotResideInNamespace("OpsPilot.Hosting.Integrations")
            .Should().NotDependOnAny(
                Types().That().ResideInAssembly(Prometheus).Or().ResideInAssembly(Loki).Or().Are(typeof(IIntegrationProvider)))
            .Check(Architecture);
    }

    [Fact]
    public void InnerLayers_ShouldNotUseSerilog()
    {
        foreach (Assembly assembly in new[] { Domain, Application, Infrastructure })
        {
            Assert.DoesNotContain(
                assembly.GetReferencedAssemblies(),
                reference => reference.Name?.StartsWith("Serilog", StringComparison.Ordinal) == true
            );
        }
    }

    [Fact]
    public void Hosts_ShouldNotUseDatabaseOrIdentityPackagesDirectly()
    {
        foreach (Assembly assembly in new[] { Api, Worker })
        {
            Assert.DoesNotContain(
                assembly.GetReferencedAssemblies(),
                reference => DatabaseAndIdentityPackages.Any(prefix => reference.Name?.StartsWith(prefix, StringComparison.Ordinal) == true)
            );
        }
    }

    [Theory]
    [InlineData("CancelInvestigation")]
    [InlineData("CreateInvestigation")]
    [InlineData("GetInvestigation")]
    [InlineData("ListInvestigations")]
    [InlineData("ProcessInvestigation")]
    [InlineData("RetryInvestigation")]
    public void InvestigationUseCases_ShouldNotDependOnEachOther(string useCase)
    {
        Types().That().ResideInNamespace($"OpsPilot.Application.Investigations.{useCase}")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceMatching(@"^OpsPilot\.Application\.Investigations\.\w+$")
                    .And().DoNotResideInNamespace($"OpsPilot.Application.Investigations.{useCase}"))
            .Check(Architecture);
    }

    [Theory]
    [InlineData("AIProviders", "Accounts")]
    [InlineData("Accounts", "AIProviders")]
    [InlineData("AIProviders", "Analysis")]
    [InlineData("Analysis", "AIProviders")]
    [InlineData("AIProviders", "Evidence")]
    [InlineData("Evidence", "AIProviders")]
    [InlineData("AIProviders", "Integrations")]
    [InlineData("Integrations", "AIProviders")]
    [InlineData("AIProviders", "Investigations")]
    [InlineData("Investigations", "AIProviders")]
    [InlineData("AIProviders", "Workspaces")]
    [InlineData("Workspaces", "AIProviders")]
    [InlineData("Accounts", "Integrations")]
    [InlineData("Accounts", "Investigations")]
    [InlineData("Accounts", "Workspaces")]
    [InlineData("Accounts", "Evidence")]
    [InlineData("Accounts", "Analysis")]
    [InlineData("Analysis", "Accounts")]
    [InlineData("Analysis", "Evidence")]
    [InlineData("Analysis", "Integrations")]
    [InlineData("Analysis", "Investigations")]
    [InlineData("Analysis", "Workspaces")]
    [InlineData("Evidence", "Accounts")]
    [InlineData("Evidence", "Analysis")]
    [InlineData("Evidence", "Integrations")]
    [InlineData("Evidence", "Investigations")]
    [InlineData("Evidence", "Workspaces")]
    [InlineData("Integrations", "Accounts")]
    [InlineData("Integrations", "Analysis")]
    [InlineData("Integrations", "Evidence")]
    [InlineData("Integrations", "Investigations")]
    [InlineData("Integrations", "Workspaces")]
    [InlineData("Investigations", "Accounts")]
    [InlineData("Investigations", "Analysis")]
    [InlineData("Investigations", "Evidence")]
    [InlineData("Investigations", "Integrations")]
    [InlineData("Investigations", "Workspaces")]
    [InlineData("Workspaces", "Accounts")]
    [InlineData("Workspaces", "Analysis")]
    [InlineData("Workspaces", "Evidence")]
    [InlineData("Workspaces", "Integrations")]
    [InlineData("Workspaces", "Investigations")]
    [InlineData("RcaDocuments", "Accounts")]
    [InlineData("Accounts", "RcaDocuments")]
    [InlineData("RcaDocuments", "AIProviders")]
    [InlineData("AIProviders", "RcaDocuments")]
    [InlineData("RcaDocuments", "Analysis")]
    [InlineData("Analysis", "RcaDocuments")]
    [InlineData("RcaDocuments", "Evidence")]
    [InlineData("Evidence", "RcaDocuments")]
    [InlineData("RcaDocuments", "Integrations")]
    [InlineData("Integrations", "RcaDocuments")]
    [InlineData("RcaDocuments", "Investigations")]
    [InlineData("Investigations", "RcaDocuments")]
    [InlineData("RcaDocuments", "Workspaces")]
    [InlineData("Workspaces", "RcaDocuments")]
    public void DomainFeatures_ShouldNotDependOnEachOther(string feature, string other)
    {
        Types().That().ResideInNamespace($"OpsPilot.Domain.{feature}")
            .Should().NotDependOnAny(Types().That().ResideInNamespace($"OpsPilot.Domain.{other}"))
            .Check(Architecture);
    }

    [Theory]
    [InlineData("AIProviders")]
    [InlineData("Analysis")]
    [InlineData("Integrations")]
    [InlineData("RcaDocuments")]
    [InlineData("Workspaces")]
    public void UseCases_ShouldNotDependOnEachOther(string feature)
    {
        string root = $"OpsPilot.Application.{feature}";
        string[] useCases =
        [
            .. Application.GetTypes()
                .Select(type => type.Namespace)
                .OfType<string>()
                .Where(name => name.StartsWith($"{root}.", StringComparison.Ordinal))
                .Distinct(),
        ];

        Assert.NotEmpty(useCases);
        Assert.All(useCases, useCase => Types().That().ResideInNamespace(useCase)
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceMatching($@"^OpsPilot\.Application\.{feature}\.\w+$")
                    .And().DoNotResideInNamespace(useCase))
            .Check(Architecture));
    }

    private static void AssertNoDependency(Assembly source, params Assembly[] forbidden)
    {
        foreach (Assembly target in forbidden)
        {
            Types().That().ResideInAssembly(source)
                .Should().NotDependOnAny(Types().That().ResideInAssembly(target))
                .Check(Architecture);
        }
    }

    private static Assembly LoadWorker()
    {
        return Assembly.Load("OpsPilot.Worker");
    }
}
