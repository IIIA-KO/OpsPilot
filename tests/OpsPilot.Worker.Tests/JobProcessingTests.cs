using OpsPilot.Application.Jobs;
using OpsPilot.Domain;

namespace OpsPilot.Worker.Tests;

public sealed class JobProcessingTests
{
    [Fact]
    public async Task Worker_ShouldCompleteCreatedInvestigation()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        Guid id = await database.CreateInvestigationAsync();

        await using TestWorker worker = await TestWorker.StartAsync(database);

        await database.WaitForStatusAsync(id, "Completed");
        JobRow job = await database.JobAsync(id);
        Assert.Equal("Completed", job.Status);
        Assert.Equal(1, job.Attempts);
        Assert.Null(job.LockedBy);
        await Wait.UntilAsync(() => worker.Logs.Contains("\"Outcome\":\"Completed\""), "the outcome is logged");
        Assert.Contains($"\"InvestigationId\":\"{id}\"", worker.Logs.Text, StringComparison.Ordinal);
        Assert.Contains("\"DurationMs\":", worker.Logs.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Worker_ShouldNeverExceedConcurrencyLimit()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        List<Guid> ids = [];
        for (int index = 0; index < 6; index++)
        {
            ids.Add(await database.CreateInvestigationAsync());
        }

        using var gate = new SemaphoreSlim(0);
        var steps = new FakeSteps
        {
            Collect = async (_, cancellationToken) =>
            {
                await gate.WaitAsync(cancellationToken);
                return new Success();
            },
        };
        await using TestWorker worker = await TestWorker.StartAsync(
            database,
            steps,
            new() { ["MaximumConcurrentJobs"] = "2" }
        );

        for (int started = 2; started <= ids.Count; started++)
        {
            await Wait.UntilAsync(() => steps.Collected.Count == started && steps.Active == 2, "two jobs are running");
            Assert.Equal(2, await database.CountAsync("SELECT count(*) FROM background_jobs WHERE status = 'Processing'"));
            gate.Release();
        }

        gate.Release();
        foreach (Guid id in ids)
        {
            await database.WaitForStatusAsync(id, "Completed");
        }

        Assert.Equal(2, steps.MaximumActive);
    }

    [Fact]
    public async Task Workers_ShouldNeverProcessSameJobTwice()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        List<Guid> ids = [];
        for (int index = 0; index < 30; index++)
        {
            ids.Add(await database.CreateInvestigationAsync());
        }

        using var gate = new SemaphoreSlim(0);
        FakeSteps firstSteps = Gated(gate);
        FakeSteps secondSteps = Gated(gate);
        await using TestWorker first = await TestWorker.StartAsync(database, firstSteps);
        await using TestWorker second = await TestWorker.StartAsync(database, secondSteps);
        await Wait.UntilAsync(
            () => !firstSteps.Collected.IsEmpty && !secondSteps.Collected.IsEmpty,
            "both workers hold jobs"
        );
        gate.Release(ids.Count);

        await Wait.UntilAsync(
            async () => await database.CountAsync("SELECT count(*) FROM background_jobs WHERE status = 'Completed'") == 30,
            "all jobs are completed"
        );
        Assert.Equal(ids.Order(), firstSteps.Collected.Concat(secondSteps.Collected).Order());
        Assert.Equal(0, await database.CountAsync("SELECT count(*) FROM background_jobs WHERE attempts <> 1"));
    }

    [Fact]
    public async Task Worker_ShouldRecoverJob_WhenAnotherWorkerDied()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        Guid id = await database.CreateInvestigationAsync();
        await database.ClaimAndAbandonAsync();
        Assert.Equal("CollectingEvidence", (await database.InvestigationAsync(id)).Status);

        await using TestWorker worker = await TestWorker.StartAsync(database);

        await database.WaitForStatusAsync(id, "Completed");
        Assert.Equal(2, (await database.JobAsync(id)).Attempts);
    }

    [Fact]
    public async Task Maintenance_ShouldFailExhaustedJobsAndRemoveExpiredRecords()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        Guid id = await database.CreateInvestigationAsync("key-1");
        await database.ExecuteAsync("UPDATE background_jobs SET max_attempts = 1");
        await database.ExecuteAsync(
            "UPDATE idempotency_records SET created_at = now() - interval '2 days', expires_at = now() - interval '1 day'"
        );
        await database.ClaimAndAbandonAsync();
        await database.ExecuteAsync(
            """
            INSERT INTO user_sessions (id, key_hash, user_id, created_at, expires_at, absolute_expires_at)
            SELECT gen_random_uuid(), sha256(state::bytea), id, now() - interval '2 days',
                now() + CASE state WHEN 'live' THEN interval '1 day' ELSE interval '-1 day' END,
                now() + interval '2 days'
            FROM users CROSS JOIN (VALUES ('live'), ('expired')) AS states (state)
            """
        );

        await using TestWorker worker = await TestWorker.StartAsync(database);

        await database.WaitForStatusAsync(id, "Failed");
        Assert.Equal("Investigations.ProcessingInterrupted", (await database.InvestigationAsync(id)).FailureCode);
        Assert.Equal("Jobs.LeaseExpired", (await database.JobAsync(id)).LastErrorCode);
        await Wait.UntilAsync(
            async () => await database.CountAsync("SELECT count(*) FROM idempotency_records") == 0,
            "the expired record is removed"
        );
        await Wait.UntilAsync(
            async () => await database.CountAsync("SELECT count(*) FROM user_sessions WHERE expires_at <= now()") == 0,
            "the expired session is removed"
        );
        Assert.Equal(1L, await database.CountAsync("SELECT count(*) FROM user_sessions"));
        Assert.Empty(worker.Steps.Collected);
    }

    [Fact]
    public async Task Maintenance_ShouldRemoveOnlyFinishedJobsAndAuditEventsPastTheirRetention()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using (await TestWorker.StartAsync(database))
        {
            foreach (string _ in (string[])["old", "recent"])
            {
                await database.WaitForStatusAsync(await database.CreateInvestigationAsync(), "Completed");
            }
        }

        Guid waiting = await database.CreateInvestigationAsync();
        await database.ExecuteAsync(
            """
            UPDATE background_jobs SET available_at = now() + interval '1 day', created_at = now() - interval '9 days'
            WHERE status = 'Pending';
            UPDATE background_jobs SET completed_at = now() - interval '6 days' WHERE status = 'Completed';
            UPDATE background_jobs SET completed_at = now() - interval '8 days'
            WHERE id = (SELECT min(id::text)::uuid FROM background_jobs WHERE status = 'Completed');
            DELETE FROM audit_events;
            INSERT INTO audit_events (id, actor_type, action, outcome, created_at)
            SELECT gen_random_uuid(), 'System', 'Test.' || days, 'Success', now() - make_interval(days => days)
            FROM unnest(ARRAY[19, 21]) AS days;
            """
        );

        await using TestWorker worker = await TestWorker.StartAsync(
            database,
            extraSettings: new() { ["Retention:FinishedJobsDays"] = "7", ["Retention:AuditEventsDays"] = "20" }
        );

        await Wait.UntilAsync(
            async () => await database.CountAsync("SELECT count(*) FROM background_jobs") == 2
                && await database.CountAsync("SELECT count(*) FROM audit_events") == 1,
            "the old job and the old audit event are removed"
        );
        Assert.Equal("Pending", (await database.JobAsync(waiting)).Status);
        Assert.Equal(1L, await database.CountAsync("SELECT count(*) FROM audit_events WHERE action = 'Test.19'"));
        Assert.Equal(3L, await database.CountAsync("SELECT count(*) FROM investigations"));
    }

    [Fact]
    public async Task Worker_ShouldRetryAndFailWithRedactedDiagnostics_WhenFailureIsTransient()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        Guid id = await database.CreateInvestigationAsync();
        var steps = new FakeSteps
        {
            Collect = (_, _) => throw new TransientJobException("Upstream refused password=canary-secret-93"),
        };

        await using TestWorker worker = await TestWorker.StartAsync(database, steps);

        await database.WaitForStatusAsync(id, "Failed");
        InvestigationRow investigation = await database.InvestigationAsync(id);
        Assert.Equal("Investigations.ProcessingFailed", investigation.FailureCode);
        Assert.DoesNotContain("Upstream", investigation.FailureMessage, StringComparison.Ordinal);
        JobRow job = await database.JobAsync(id);
        Assert.Equal("Failed", job.Status);
        Assert.Equal(3, job.Attempts);
        Assert.Equal(3, steps.Collected.Count);
        Assert.Contains("[REDACTED]", job.LastErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("canary-secret-93", job.LastErrorMessage, StringComparison.Ordinal);
        await Wait.UntilAsync(() => worker.Logs.Contains("\"Outcome\":\"Failed\""), "the failure is logged");
        Assert.Contains("Upstream refused password=[REDACTED]", worker.Logs.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("canary-secret-93", worker.Logs.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Worker_ShouldStopRunningStep_WhenCancellationIsRequested()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        Guid id = await database.CreateInvestigationAsync();
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var steps = new FakeSteps { Collect = BlockUntilCancelled(observed) };
        await using TestWorker worker = await TestWorker.StartAsync(database, steps);
        await Wait.UntilAsync(() => steps.Active == 1, "the step is running");

        await database.CancelAsync(id);

        await database.WaitForStatusAsync(id, "Cancelled");
        Assert.True(observed.Task.IsCompletedSuccessfully);
        Assert.Equal("Cancelled", (await database.JobAsync(id)).Status);
    }

    [Fact]
    public async Task Heartbeat_ShouldKeepLease_WhenJobIsLong()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        Guid id = await database.CreateInvestigationAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var steps = new FakeSteps
        {
            Collect = async (_, cancellationToken) =>
            {
                await release.Task.WaitAsync(cancellationToken);
                return new Success();
            },
        };
        await using TestWorker worker = await TestWorker.StartAsync(
            database,
            steps,
            new() { ["LeaseDurationSeconds"] = "3" }
        );
        await Wait.UntilAsync(() => steps.Active == 1, "the step is running");
        DateTime firstExpiry = (await database.JobAsync(id)).LockedUntil!.Value;

        await Wait.UntilAsync(() => DateTime.UtcNow > firstExpiry.AddSeconds(1), "the first lease is over");

        Assert.Null(await database.ClaimAsync());
        Assert.Equal(1, steps.Active);
        release.SetResult();
        await database.WaitForStatusAsync(id, "Completed");
        Assert.Equal(1, (await database.JobAsync(id)).Attempts);
    }

    [Fact]
    public async Task Worker_ShouldInterruptJobWithoutWriting_WhenLeaseIsLost()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        Guid id = await database.CreateInvestigationAsync();
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var steps = new FakeSteps { Collect = BlockUntilCancelled(observed) };
        await using TestWorker worker = await TestWorker.StartAsync(database, steps);
        await Wait.UntilAsync(() => steps.Active == 1, "the step is running");

        await database.ExecuteAsync("UPDATE background_jobs SET locked_by = 'someone-else'");

        await Wait.UntilAsync(() => worker.Logs.Contains("\"Outcome\":\"LeaseLost\""), "the lease loss is logged");
        Assert.True(observed.Task.IsCompletedSuccessfully);
        Assert.Equal("CollectingEvidence", (await database.InvestigationAsync(id)).Status);
        Assert.Equal("someone-else", (await database.JobAsync(id)).LockedBy);
    }

    private static FakeSteps Gated(SemaphoreSlim gate) =>
        new()
        {
            Collect = async (_, cancellationToken) =>
            {
                await gate.WaitAsync(cancellationToken);
                return new Success();
            },
        };

    private static Func<Application.Investigations.InvestigationDetails, CancellationToken, Task<Result>> BlockUntilCancelled(
        TaskCompletionSource observed
    ) =>
        async (_, cancellationToken) =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                observed.TrySetResult();
                throw;
            }

            return new Success();
        };
}
