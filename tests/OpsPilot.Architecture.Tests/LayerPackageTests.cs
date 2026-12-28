using System.Xml.Linq;

namespace OpsPilot.Architecture.Tests;

public sealed class LayerPackageTests
{
    [Theory]
    [InlineData("Domain")]
    [InlineData("Application")]
    [InlineData("AI.Abstractions")]
    [InlineData("AI.Anthropic")]
    [InlineData("AI.OpenAICompatible")]
    [InlineData("Integrations.Abstractions")]
    [InlineData("Integrations.Prometheus")]
    [InlineData("Integrations.Loki")]
    public void InnerLayer_ShouldUsePlainSdk(string project)
    {
        XDocument csproj = LoadProject(project);

        Assert.Equal("Microsoft.NET.Sdk", (string?)csproj.Root?.Attribute("Sdk"));
    }

    [Theory]
    [InlineData("Domain")]
    [InlineData("Application")]
    [InlineData("AI.Abstractions")]
    [InlineData("AI.Anthropic")]
    [InlineData("AI.OpenAICompatible")]
    [InlineData("Integrations.Abstractions")]
    [InlineData("Integrations.Prometheus")]
    [InlineData("Integrations.Loki")]
    public void InnerLayer_ShouldNotHavePackageOrFrameworkReferences(string project)
    {
        XDocument csproj = LoadProject(project);

        Assert.Empty(csproj.Descendants("PackageReference"));
        Assert.Empty(csproj.Descendants("FrameworkReference"));
    }

    [Fact]
    public void Infrastructure_ShouldNotReferenceAWebFramework()
    {
        XDocument csproj = LoadProject("Infrastructure");

        Assert.Empty(csproj.Descendants("FrameworkReference"));
        Assert.Equal("Microsoft.NET.Sdk", (string?)csproj.Root?.Attribute("Sdk"));
    }

    [Theory]
    [InlineData("Domain")]
    [InlineData("Application")]
    [InlineData("Infrastructure")]
    public void HostPackages_ShouldStayOutOfInnerLayers(string project)
    {
        string[] hostOnly = ["Serilog", "Scalar.AspNetCore", "Microsoft.AspNetCore.OpenApi"];

        string[] references =
        [
            .. LoadProject(project)
                .Descendants("PackageReference")
                .Select(reference => (string?)reference.Attribute("Include") ?? string.Empty),
        ];

        Assert.DoesNotContain(references, reference => hostOnly.Any(prefix => reference.StartsWith(prefix, StringComparison.Ordinal)));
    }

    [Fact]
    public void DevelopmentSettings_ShouldNotBePublished()
    {
        XElement content = Assert.Single(
            LoadProject("Api").Descendants("Content"),
            element => (string?)element.Attribute("Update") == "appsettings.Development.json"
        );

        Assert.Equal("Never", (string?)content.Attribute("CopyToPublishDirectory"));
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
