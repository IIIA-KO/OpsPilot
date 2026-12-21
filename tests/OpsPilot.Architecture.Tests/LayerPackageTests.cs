using System.Xml.Linq;

namespace OpsPilot.Architecture.Tests;

public sealed class LayerPackageTests
{
    [Theory]
    [InlineData("Domain")]
    [InlineData("Application")]
    public void Inner_layer_uses_the_plain_sdk(string project)
    {
        XDocument csproj = LoadProject(project);

        Assert.Equal("Microsoft.NET.Sdk", (string?)csproj.Root?.Attribute("Sdk"));
    }

    [Theory]
    [InlineData("Domain")]
    [InlineData("Application")]
    public void Inner_layer_has_no_package_or_framework_references(string project)
    {
        XDocument csproj = LoadProject(project);

        Assert.Empty(csproj.Descendants("PackageReference"));
        Assert.Empty(csproj.Descendants("FrameworkReference"));
    }

    private static XDocument LoadProject(string project)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "OpsPilot.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        return XDocument.Load(Path.Combine(root.FullName, "src", $"OpsPilot.{project}", $"OpsPilot.{project}.csproj"));
    }
}
