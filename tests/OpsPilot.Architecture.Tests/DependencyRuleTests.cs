using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using OpsPilot.Application;
using OpsPilot.Domain;
using OpsPilot.Infrastructure;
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

    private static readonly string[] DatabaseAndIdentityPackages =
        ["Npgsql", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore.Identity"];

    private static readonly ArchUnitNET.Domain.Architecture Architecture =
        new ArchLoader().LoadAssemblies(Domain, Application, Infrastructure, Api, Worker).Build();

    [Fact]
    public void DomainLayer_ShouldNotDependOnOtherLayers()
    {
        AssertNoDependency(Domain, Application, Infrastructure, Api, Worker);
    }

    [Fact]
    public void ApplicationLayer_ShouldOnlyDependOnDomainLayer()
    {
        AssertNoDependency(Application, Infrastructure, Api, Worker);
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
    [InlineData("Accounts", "Investigations")]
    [InlineData("Accounts", "Workspaces")]
    [InlineData("Investigations", "Accounts")]
    [InlineData("Investigations", "Workspaces")]
    [InlineData("Workspaces", "Accounts")]
    [InlineData("Workspaces", "Investigations")]
    public void DomainFeatures_ShouldNotDependOnEachOther(string feature, string other)
    {
        Types().That().ResideInNamespace($"OpsPilot.Domain.{feature}")
            .Should().NotDependOnAny(Types().That().ResideInNamespace($"OpsPilot.Domain.{other}"))
            .Check(Architecture);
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
