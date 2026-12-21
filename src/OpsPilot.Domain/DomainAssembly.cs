using System.Reflection;

namespace OpsPilot.Domain;

public static class DomainAssembly
{
    public static Assembly Value => typeof(DomainAssembly).Assembly;
}
