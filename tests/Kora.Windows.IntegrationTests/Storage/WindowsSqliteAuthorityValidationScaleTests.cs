using AwesomeAssertions;

using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteAuthorityValidationScaleTests
{
    private static readonly int[] Sizes = [15, 30, 60];

    // f(4N) - 3f(2N) + 2f(N) cancels constant and linear work; any quadratic term remains.
    private const double MaximumCurvature = 0.02;
    [WindowsFact]
    public async Task Question_without_exact_task_intent_in_any_session_is_rejected()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var tasks = new List<HostId<TaskIdentity>>();
        for (var session = 0; session < 3; session++)
        {
            if (session > 0)
            {
                f.Request = InteractionStorageFixture.NewRequest();
                await f.AdmitAsync(newSession: true);
            }
            tasks.Add((await f.PresentAsync()).Key.Request.TaskId);
        }
        var missing = tasks[1].Value.ToString("D");
        f.Mutate($"DELETE FROM host_task_runs WHERE task_id='{missing}'; DELETE FROM host_task_events WHERE task_id='{missing}'; DELETE FROM host_tasks WHERE task_id='{missing}';");

        var read = () => f.Store.ReadSessionAsync(f.Request.SessionId, f.Token).AsTask();

        await read.Should().ThrowAsync<InvalidDataException>().WithMessage("The authoritative question has no exact durable task intent.");
    }

    [WindowsFact]
    public async Task Authority_validation_work_grows_linearly_with_sessions_that_hold_questions()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        _ = await f.PresentAsync();
        var sessions = 1;
        var steps = new List<long>();
        foreach (var target in Sizes)
        {
            for (; sessions < target; sessions++)
            {
                f.Request = InteractionStorageFixture.NewRequest();
                await f.AdmitAsync(newSession: true);
                _ = await f.PresentAsync();
            }
            steps.Add(ValidationSteps(f));
        }

        Curvature(steps).Should().BeLessThan(MaximumCurvature, "validation steps were {0}", string.Join(',', steps));
    }

    [WindowsFact]
    public async Task Authority_validation_work_grows_linearly_with_one_long_lived_session()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var anchor = f.Request.SessionId;
        var unit = 0;
        var steps = new List<long>();
        foreach (var target in Sizes)
        {
            for (; unit < target; unit++)
            {
                f.Request = InteractionStorageFixture.NewRequest(anchor);
                await f.AdmitAsync(newSession: false);
                switch (unit % 3)
                {
                    case 0:
                        await WindowsSqliteSessionWorkspaceTests.FinishAsync(f, HostTaskState.Succeeded);
                        break;
                    case 1:
                        _ = await f.PresentAsync();
                        break;
                    default:
                        _ = await f.GrantAsync("once");
                        break;
                }
            }
            steps.Add(ValidationSteps(f));
        }

        Curvature(steps).Should().BeLessThan(MaximumCurvature, "validation steps were {0}", string.Join(',', steps));
    }

    private static double Curvature(IReadOnlyList<long> steps) =>
        (steps[2] - (3.0 * steps[1]) + (2.0 * steps[0])) / steps[2];

    // SQLite virtual-machine steps are deterministic for a data shape, unlike elapsed time.
    private static long ValidationSteps(InteractionStorageFixture f)
    {
        using var connection = f.OpenRaw();
        long steps = 0;
        SQLitePCL.raw.sqlite3_progress_handler(connection.Handle, 1, _ => { steps++; return 0; }, null);
        WindowsSqliteHostInteractionStore.ValidateAuthority(connection);
        SQLitePCL.raw.sqlite3_progress_handler(connection.Handle, 0, null, null);
        return steps;
    }
}
