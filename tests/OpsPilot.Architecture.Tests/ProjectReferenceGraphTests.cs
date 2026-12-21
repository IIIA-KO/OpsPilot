using System.Xml.Linq;

namespace OpsPilot.Architecture.Tests;

public sealed class ProjectReferenceGraphTests
{
    private static readonly Lazy<IReadOnlyDictionary<string, string[]>> Graph = new(LoadGraph);

    [Fact]
    public void Graph_contains_all_phase_zero_projects()
    {
        string[] expected = ["Domain", "Application", "Infrastructure", "Api", "Worker"];

        Assert.Equal(expected.Order(), Graph.Value.Keys.Order());
    }

    [Fact]
    public void Domain_references_no_other_project()
    {
        Assert.Empty(Graph.Value["Domain"]);
    }

    [Fact]
    public void Application_references_only_Domain()
    {
        Assert.All(Graph.Value["Application"], reference => Assert.Equal("Domain", reference));
    }

    [Fact]
    public void Infrastructure_does_not_reference_Api_or_Worker()
    {
        Assert.DoesNotContain("Api", Graph.Value["Infrastructure"]);
        Assert.DoesNotContain("Worker", Graph.Value["Infrastructure"]);
    }

    [Fact]
    public void Api_and_Worker_do_not_reference_each_other()
    {
        Assert.DoesNotContain("Worker", Graph.Value["Api"]);
        Assert.DoesNotContain("Api", Graph.Value["Worker"]);
    }

    [Fact]
    public void No_project_references_Api_or_Worker()
    {
        foreach (string[] references in Graph.Value.Values)
        {
            Assert.DoesNotContain("Api", references);
            Assert.DoesNotContain("Worker", references);
        }
    }

    [Fact]
    public void Graph_has_no_cycles()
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
