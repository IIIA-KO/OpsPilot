using System.Reflection;

namespace OpsPilot.Application;

public static class ApplicationAssembly
{
    public static Assembly Value => typeof(ApplicationAssembly).Assembly;
}
