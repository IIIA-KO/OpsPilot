using System.Reflection;

namespace OpsPilot.Infrastructure;

public static class InfrastructureAssembly
{
    public static Assembly Value => typeof(InfrastructureAssembly).Assembly;
}
