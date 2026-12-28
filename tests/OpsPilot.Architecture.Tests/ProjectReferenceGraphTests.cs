using System.Xml.Linq;

namespace OpsPilot.Architecture.Tests;

public sealed class ProjectReferenceGraphTests
{
    private static readonly Lazy<IReadOnlyDictionary<string, string[]>> Graph = new(LoadGraph);

    [Fact]
    public void ProjectGraph_ShouldContainOnlyKnownProjects()
    {
        string[] expected =
        [
            "Domain", "Application", "Infrastructure", "Api", "Worker",
            "Integrations.Abstractions", "Integrations.Prometheus", "Integrations.Loki",
            "AI.Abstractions", "AI.Anthropic", "AI.OpenAICompatible",
        ];

        Assert.Equal(expected.Order(), Graph.Value.Keys.Order());
    }

    [Fact]
    public void DomainProject_ShouldNotReferenceOtherProjects()
    {
        Assert.Empty(Graph.Value["Domain"]);
    }

    [Fact]
    public void ApplicationProject_ShouldOnlyReferenceDomainAndProviderContracts()
    {
        Assert.Equal(["AI.Abstractions", "Domain", "Integrations.Abstractions"], Graph.Value["Application"].Order());
    }

    [Theory]
    [InlineData("AI.Abstractions")]
    [InlineData("Integrations.Abstractions")]
    public void ProviderContracts_ShouldOnlyReferenceDomain(string contracts)
    {
        Assert.Equal(["Domain"], Graph.Value[contracts]);
    }

    [Theory]
    [InlineData("AI.Anthropic", "AI.Abstractions")]
    [InlineData("AI.OpenAICompatible", "AI.Abstractions")]
    [InlineData("Integrations.Prometheus", "Integrations.Abstractions")]
    [InlineData("Integrations.Loki", "Integrations.Abstractions")]
    public void ProviderAdapters_ShouldOnlyReferenceTheirContracts(string adapter, string contracts)
    {
        Assert.Equal([contracts], Graph.Value[adapter]);
    }

    [Theory]
    [InlineData("AI.Anthropic")]
    [InlineData("AI.OpenAICompatible")]
    public void AIAdapters_ShouldBeReferencedOnlyByTheWorker(string adapter)
    {
        Assert.Equal(["Worker"], Graph.Value.Where(x => x.Value.Contains(adapter)).Select(x => x.Key));
    }

    [Theory]
    [InlineData("Integrations.Prometheus")]
    [InlineData("Integrations.Loki")]
    public void ProviderAdapters_ShouldBeReferencedOnlyByHosts(string adapter)
    {
        Assert.All(
            Graph.Value.Where(x => x.Value.Contains(adapter)),
            project => Assert.True(project.Key is "Api" or "Worker", project.Key)
        );
    }

    [Fact]
    public void InfrastructureProject_ShouldNotReferenceApiOrWorker()
    {
        Assert.DoesNotContain("Api", Graph.Value["Infrastructure"]);
        Assert.DoesNotContain("Worker", Graph.Value["Infrastructure"]);
    }

    [Fact]
    public void ApiAndWorkerProjects_ShouldNotReferenceEachOther()
    {
        Assert.DoesNotContain("Worker", Graph.Value["Api"]);
        Assert.DoesNotContain("Api", Graph.Value["Worker"]);
    }

    [Fact]
    public void Projects_ShouldNotReferenceApiOrWorker()
    {
        foreach (string[] references in Graph.Value.Values)
        {
            Assert.DoesNotContain("Api", references);
            Assert.DoesNotContain("Worker", references);
        }
    }

    [Fact]
    public void ProjectGraph_ShouldNotHaveCycles()
    {
        foreach (string project in Graph.Value.Keys)
        {
            Assert.False(Reaches(project, project), $"{project} is part of a reference cycle.");
        }
    }

    private static bool Reaches(string from, string target)
    {
        var visited = new HashSet<string>();
        var pending = new Stack<string>(Graph.Value[from]);
        while (pending.TryPop(out string? current))
        {
            if (current == target)
            {
                return true;
            }

            if (visited.Add(current))
            {
                foreach (string next in Graph.Value[current])
                {
                    pending.Push(next);
                }
            }
        }

        return false;
    }

    private static Dictionary<string, string[]> LoadGraph()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "OpsPilot.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        string srcDirectory = Path.Combine(root.FullName, "src");
        var graph = new Dictionary<string, string[]>();
        foreach (string csproj in Directory.EnumerateFiles(srcDirectory, "OpsPilot.*.csproj", SearchOption.AllDirectories))
        {
            string name = Path.GetFileNameWithoutExtension(csproj)["OpsPilot.".Length..];
            graph[name] = [.. XDocument.Load(csproj)
                .Descendants("ProjectReference")
                .Select(element => (string?)element.Attribute("Include") ?? string.Empty)
                .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')))
                .Where(reference => reference.StartsWith("OpsPilot.", StringComparison.Ordinal))
                .Select(reference => reference["OpsPilot.".Length..])];
        }

        return graph;
    }
}
