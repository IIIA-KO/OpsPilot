using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Domain;
using OpsPilot.Infrastructure;
using OpsPilot.Testing;
using OpsPilot.Worker.Commands;
using OpsPilot.Worker.Extensions;

namespace OpsPilot.Worker.Tests;

public sealed class DemoRecordingTests : IAsyncLifetime
{
    private PostgresDatabase? _database;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        this._database = await PostgresDatabase.CreateAsync(cancellationToken: Token);
    }

    public async ValueTask DisposeAsync()
    {
        if (this._database is not null)
        {
            await this._database.DisposeAsync();
        }
    }

    [Fact]
    public async Task PrepareDemo_ShouldImportEveryRecordingOnce_EvenWhenRunAgain()
    {
        await using WebApplication app = this.Build("Recorded");
        IReadOnlyList<DemoRecording> recordings = app.Services.GetRequiredService<IDemoRecordings>().List;

        CommandRun first = await RunAsync(app, "prepare-demo");
        CommandRun second = await RunAsync(app, "prepare-demo");

        Assert.Equal((0, 0), (first.ExitCode, second.ExitCode));
        Assert.NotEmpty(recordings);
        Assert.Equal(recordings.Count, recordings.Select(x => x.Incident.Id).Distinct().Count());
        Assert.Equal(recordings.Count, await this.CountAsync("investigations WHERE status = 'Completed'"));
        Assert.Equal(recordings.Count, await this.CountAsync("investigation_results"));
        Assert.Equal(recordings.Count, await this.CountAsync("rca_documents"));
        Assert.Equal(0L, await this.CountAsync("ai_providers"));
        Assert.Equal(0L, await this.CountAsync("background_jobs"));
        Assert.Equal(0L, await this.CountAsync(
            """
            investigation_results r
            CROSS JOIN LATERAL jsonb_path_query(r.content::jsonb, '$.**.evidenceIds[*]') AS cited
            WHERE NOT EXISTS (
                SELECT 1 FROM evidence e
                WHERE e.workspace_id = r.workspace_id AND e.investigation_id = r.investigation_id
                    AND e.id = (cited #>> '{}')::uuid)
            """
        ));
    }

    [Fact]
    public async Task RecordDemo_ShouldWriteTheRecordingsThatWereImported()
    {
        IReadOnlyList<DemoRecording> recordings;
        await using (WebApplication recorded = this.Build("Recorded"))
        {
            recordings = recorded.Services.GetRequiredService<IDemoRecordings>().List;
            await RunAsync(recorded, "prepare-demo");
        }

        await using WebApplication live = this.Build("Live", [.. recordings.Select(x => x.Incident)]);
        foreach (DemoRecording recording in recordings)
        {
            CommandRun run = await RunAsync(live, "record-demo", "--incident", recording.Incident.Id);
            await using Stream file = typeof(DemoExtensions).Assembly
                .GetManifestResourceStream($"demo-recordings/{recording.Incident.Id}")!;

            Assert.Equal(0, run.ExitCode);
            Assert.True(
                JsonNode.DeepEquals(await JsonNode.ParseAsync(file, cancellationToken: Token), JsonNode.Parse(run.Output)),
                recording.Incident.Id
            );
        }

        CommandRun unknown = await RunAsync(live, "record-demo", "--incident", "unknown");
        Assert.Equal(1, unknown.ExitCode);
        Assert.Empty(unknown.Output);
    }

    [Fact]
    public async Task RecordDemo_ShouldRefuse_WhenThereIsNothingFinishedOrTheDemoIsRecorded()
    {
        var incident = new DemoIncident("new-incident", "New", "service", "Summary", "Symptoms", "Cause", 300);
        await using WebApplication live = this.Build("Live", incident);
        await using WebApplication recorded = this.Build("Recorded", incident);
        await RunAsync(live, "prepare-demo");

        CommandRun nothing = await RunAsync(live, "record-demo", "--incident", incident.Id);
        CommandRun wrongMode = await RunAsync(recorded, "record-demo", "--incident", incident.Id);
        CommandRun wrongArguments = await RunAsync(live, "record-demo");

        Assert.Equal((1, 1, 2), (nothing.ExitCode, wrongMode.ExitCode, wrongArguments.ExitCode));
        Assert.Contains("no finished investigation", nothing.Error);
        Assert.Contains("not Live", wrongMode.Error);
        Assert.All([nothing, wrongMode], run => Assert.Empty(run.Output));
    }

    [Theory]
    [InlineData("INSERT INTO audit_events (id, workspace_id, actor_type, action, outcome, created_at) SELECT gen_random_uuid(), id, 'User', 'Investigation.Created', 'Success', now() FROM workspaces")]
    [InlineData("INSERT INTO ai_providers (id, workspace_id, name, kind, base_url, model, created_at, updated_at, maximum_input_tokens, maximum_output_tokens, timeout_seconds) SELECT gen_random_uuid(), id, 'Paid', 'Anthropic', 'https://ai.test.invalid', 'model-one', now(), now(), 1000, 1000, 60 FROM workspaces")]
    public async Task PrepareDemo_ShouldKeepTheInvestigationsOfALiveDemo(string change)
    {
        await using WebApplication app = this.Build("Recorded");
        await RunAsync(app, "prepare-demo");
        await this.ExecuteAsync(change);
        await this.ExecuteAsync("UPDATE investigations SET title = 'Paid'");

        CommandRun run = await RunAsync(app, "prepare-demo");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("live demo", run.Error);
        Assert.True(await this.CountAsync("investigations WHERE title = 'Paid'") > 0);
    }

    [Fact]
    public async Task SetDemoAI_ShouldRefuse_WhenTheDemoShowsRecordings()
    {
        await using WebApplication app = this.Build("Recorded");
        await RunAsync(app, "prepare-demo");

        CommandRun run = await RunAsync(app, "set-demo-ai", "--type", "anthropic", "--model", "model-one");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("never calls an AI", run.Error);
        Assert.Equal(0L, await this.CountAsync("ai_providers"));
    }

    [Fact]
    public async Task RecordDemo_ShouldRefuse_WhenAnotherAccountIsNamed()
    {
        DemoRecording recording;
        await using (WebApplication recorded = this.Build("Recorded"))
        {
            recording = recorded.Services.GetRequiredService<IDemoRecordings>().List[0];
            await RunAsync(recorded, "prepare-demo");
        }

        await this.ExecuteAsync("UPDATE rca_documents SET updated_by_user_id = (SELECT m.user_id FROM workspace_memberships m WHERE m.user_id <> updated_by_user_id LIMIT 1)");
        await using WebApplication live = this.Build("Live", recording.Incident);

        CommandRun run = await RunAsync(live, "record-demo", "--incident", recording.Incident.Id);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("names an account", run.Error);
        Assert.Empty(run.Output);
    }

    [Theory]
    [InlineData("investigations", "cancellation_requested_at, completed_at, created_at, created_by_user_id, description, failure_code, failure_message, id, impact, incident_ended_at, incident_started_at, main_result_version, service_name, started_at, status, title, updated_at, workspace_id")]
    [InlineData("investigation_integrations", "integration_id, investigation_id, workspace_id")]
    [InlineData("evidence_collections", "collected_at, error_code, error_message, integration_id, investigation_id, is_truncated, item_count, job_id, outcome, query, signal, source, withheld_count, workspace_id")]
    [InlineData("evidence", "collected_at, content, content_hash, created_at, event_timestamp, evidence_request_id, evidence_type, id, investigation_id, signal, source, source_integration_id, summary, workspace_id")]
    [InlineData("analysis_requests", "ai_provider_id, ai_provider_name, context, created_at, evidence_ids, id, investigation_id, job_id, model, prompt_version, provider, purpose, workspace_id")]
    [InlineData("investigation_results", "ai_provider_id, ai_provider_name, content, created_at, duration_ms, id, included_evidence_count, input_tokens, investigation_id, model, output_tokens, prompt_version, provider, schema_version, total_evidence_count, version, workspace_id")]
    [InlineData("rca_documents", "actions, approved_at, approved_by_user_id, cause_chain, created_at, created_by_user_id, id, impact, investigation, investigation_id, open_questions, problem, remediations, resources, result_version, revision, status, updated_at, updated_by_user_id, workspace_id")]
    public async Task RecordedTable_ShouldHaveOnlyColumnsThatMayBecomePublic(string table, string columns)
    {
        // A recording is a public file. Add a new column here only when its content may be read by everyone.
        Assert.Equal(columns.Split(", ").Length, await this.CountAsync($"information_schema.columns WHERE table_schema = 'public' AND table_name = '{table}'"));
        Assert.Equal(
            0L,
            await this.CountAsync($"information_schema.columns WHERE table_schema = 'public' AND table_name = '{table}' AND column_name <> ALL (string_to_array('{columns}', ', '))")
        );
    }

    [Fact]
    public async Task Worker_ShouldLeaveJobsAlone_WhenTheDemoShowsRecordings()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        Guid id = await database.CreateInvestigationAsync();
        await database.ExecuteAsync("INSERT INTO audit_events (id, workspace_id, actor_type, action, outcome, created_at) SELECT gen_random_uuid(), id, 'User', 'Old', 'Success', now() - interval '900 days' FROM workspaces");
        Dictionary<string, string?> settings = this.Settings("Recorded");
        settings["ConnectionStrings:DefaultConnection"] = database.ApplicationConnectionString;

        await using TestWorker worker = await TestWorker.StartAsync(database, extraSettings: settings);
        await Wait.UntilAsync(async () => await database.CountAsync("SELECT count(*) FROM audit_events WHERE action = 'Old'") == 0, "maintenance has run");

        Assert.Equal(("Pending", 0), ((await database.JobAsync(id)).Status, (await database.JobAsync(id)).Attempts));
    }

    [Fact]
    public async Task Maintenance_ShouldKeepOnlyRecordings_WhenEvidenceIsOld()
    {
        await using (WebApplication app = this.Build("Recorded"))
        {
            await RunAsync(app, "prepare-demo");
        }

        await this.ExecuteAsync("UPDATE investigations SET created_at = now() - interval '900 days', updated_at = now() - interval '900 days'");
        await this.ExecuteAsync("INSERT INTO audit_events (id, workspace_id, actor_type, action, outcome, created_at) SELECT gen_random_uuid(), id, 'User', 'Old', 'Success', now() - interval '900 days' FROM workspaces");
        long evidence = await this.CountAsync("evidence");
        await this.ExecuteAsync("INSERT INTO investigations SELECT (jsonb_populate_record(i, jsonb_build_object('id', gen_random_uuid()))).* FROM investigations i LIMIT 1");
        await this.ExecuteAsync("INSERT INTO evidence SELECT (jsonb_populate_record(e, jsonb_build_object('id', gen_random_uuid(), 'investigation_id', (SELECT i.id FROM investigations i WHERE NOT EXISTS (SELECT 1 FROM evidence x WHERE x.investigation_id = i.id))))).* FROM evidence e LIMIT 1");
        await using TestDatabase other = await TestDatabase.CreateAsync();

        // The audit cleanup is the last step of a maintenance round, so the evidence cleanup is over by then.
        await using TestWorker worker = await TestWorker.StartAsync(other, extraSettings: this.Settings("Recorded"));
        await Wait.UntilAsync(async () => await this.CountAsync("audit_events WHERE action = 'Old'") == 0, "maintenance has run");

        Assert.True(evidence > 0);
        Assert.Equal(evidence, await this.CountAsync("evidence"));
        Assert.True(await this.CountAsync("investigations") > 0);
    }

    private Dictionary<string, string?> Settings(string mode)
    {
        Dictionary<string, string?> settings = new()
        {
            ["ConnectionStrings:DefaultConnection"] = this._database!.ConnectionString,
            ["Demo:Enabled"] = "true",
            ["Demo:Mode"] = mode,
            ["Security:CredentialEncryption:Key"] = Convert.ToBase64String(new byte[32].Select((_, i) => (byte)i).ToArray()),
        };
        if (mode == "Live")
        {
            settings["Security:IntegrationEndpoints:AllowedHosts:0"] = "prometheus";
            settings["Security:IntegrationEndpoints:AllowedHosts:1"] = "loki";
        }

        return settings;
    }

    private WebApplication Build(string mode, params DemoIncident[] incidents)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.Configuration.AddInMemoryCollection(this.Settings(mode));
        builder.Services.AddSingleton<IDemoIncidents>(new FixedIncidents(incidents));
        builder.ConfigureWorker();

        return builder.Build();
    }

    private static async Task<CommandRun> RunAsync(WebApplication app, params string[] arguments)
    {
        using var reader = new StringReader("sk-not-a-real-key\n");
        using var output = new StringWriter();
        using var error = new StringWriter();
        var console = new CommandConsole(reader, output, error, true, () => throw new InvalidOperationException());

        int exitCode = await OperatorCommands.RunAsync(app.Services, arguments, console, Token);

        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    private async Task<long> CountAsync(string from)
    {
        await using var connection = new NpgsqlConnection(this._database!.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {from}", connection);

        return (long)(await command.ExecuteScalarAsync(Token))!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(this._database!.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Token);
    }

    private sealed record CommandRun(int ExitCode, string Output, string Error);

    private sealed class FixedIncidents(DemoIncident[] incidents) : IDemoIncidents
    {
        public Task<Result<DemoState>> GetStateAsync(CancellationToken cancellationToken) =>
            Task.FromResult<Result<DemoState>>(new DemoState(incidents, null, null, [], []));

        public Task<Result<DemoState>> StartAsync(string incidentId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
