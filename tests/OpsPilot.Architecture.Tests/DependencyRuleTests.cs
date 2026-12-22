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

    private static readonly ArchUnitNET.Domain.Architecture Architecture =
        new ArchLoader().LoadAssemblies(Domain, Application, Infrastructure, Api, Worker).Build();

    [Fact]
    public void Domain_does_not_depend_on_other_OpsPilot_layers()
    {
        AssertNoDependency(Domain, Application, Infrastructure, Api, Worker);
    }

    [Fact]
    public void Application_depends_only_on_Domain()
    {
        AssertNoDependency(Application, Infrastructure, Api, Worker);
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_Api_or_Worker()
    {
        AssertNoDependency(Infrastructure, Api, Worker);
    }

    [Fact]
    public void Api_and_Worker_do_not_depend_on_each_other()
    {
        AssertNoDependency(Api, Worker);
        AssertNoDependency(Worker, Api);
    }

    [Fact]
    public void Inner_layers_do_not_use_Serilog()
    {
        foreach (Assembly assembly in new[] { Domain, Application, Infrastructure })
        {
            Assert.DoesNotContain(
                assembly.GetReferencedAssemblies(),
                reference => reference.Name?.StartsWith("Serilog", StringComparison.Ordinal) == true
            );
        }
    }

    [Theory]
    [InlineData("CreateInvestigation")]
    [InlineData("GetInvestigation")]
    [InlineData("ListInvestigations")]
    public void Investigation_use_cases_do_not_depend_on_each_other(string useCase)
    {
        Types().That().ResideInNamespace($"OpsPilot.Application.Investigations.{useCase}")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceMatching(@"^OpsPilot\.Application\.Investigations\.\w+$")
                    .And().DoNotResideInNamespace($"OpsPilot.Application.Investigations.{useCase}"))
            .Check(Architecture);
    }

    [Fact]
    public void Domain_features_do_not_depend_on_each_other()
    {
        Types().That().ResideInNamespace("OpsPilot.Domain.Investigations")
            .Should().NotDependOnAny(Types().That().ResideInNamespace("OpsPilot.Domain.Workspaces"))
            .Check(Architecture);
        Types().That().ResideInNamespace("OpsPilot.Domain.Workspaces")
            .Should().NotDependOnAny(Types().That().ResideInNamespace("OpsPilot.Domain.Investigations"))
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
