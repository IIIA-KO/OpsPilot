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
