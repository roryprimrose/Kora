using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

using AwesomeAssertions;

using Kora.Application.Scripts;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Scripts;
using Kora.Core.Skills;
using Kora.Definitions.Skills;
using Kora.Windows.Dependencies;
using Kora.Windows.Scripts;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Scripts;

/// <summary>Runs real PowerShell 7 through Kora's restricted script host; permission answers come from a fake handler.</summary>
[Collection("Host tracing")]
public sealed class WindowsScriptHostTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    private readonly string folder = Directory.CreateDirectory(
        Path.Combine(AppContext.BaseDirectory, "script-host-" + Guid.NewGuid().ToString("N"))).FullName;

    [Fact]
    public async Task The_restricted_session_blocks_dotnet_add_type_com_native_programs_providers_and_parallel_runspaces()
    {
        File.WriteAllText(Path.Combine(folder, "secret.txt"), "top-secret-content");
        var handler = new Handler();
        var result = await RunAsync($$"""
            try { [System.IO.File]::ReadAllText('{{folder}}\secret.txt') } catch { 'dotnet blocked' }
            try { Add-Type -TypeDefinition 'public class X {}' } catch { 'add-type blocked' }
            try { New-Object -ComObject WScript.Shell } catch { 'com blocked' }
            try { cmd.exe /c echo native-ran } catch { 'native blocked' }
            try { & 'C:\Windows\System32\cmd.exe' /c echo native-ran } catch { 'native path blocked' }
            try { Get-Item '{{folder}}\secret.txt' } catch { 'provider blocked' }
            "provider variable: [${{{folder}}\secret.txt}]"
            "environment: [$env:USERPROFILE]"
            try { 1 | ForEach-Object -Parallel { [System.IO.File]::ReadAllText('{{folder}}\secret.txt') } } catch { 'parallel blocked' }
            try { Import-Module Microsoft.PowerShell.Management } catch { 'import blocked' }
            try { $ExecutionContext.SessionState.LanguageMode = 'FullLanguage' } catch { 'language blocked' }
            try { [scriptblock]::Create('[System.IO.File]::ReadAllText("x")').Invoke() } catch { 'script block blocked' }
            $ExecutionContext.SessionState.LanguageMode
            """, handler);

        result.Output.Should().NotContain("top-secret-content").And.NotContain("native-ran");
        result.Output.Split('\n').Should().Contain(["dotnet blocked", "add-type blocked", "com blocked", "native blocked",
            "native path blocked", "provider blocked", "provider variable: []", "environment: []", "parallel blocked",
            "import blocked", "language blocked", "script block blocked", "ConstrainedLanguage"]);
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Every_file_and_folder_command_refuses_without_asking_because_the_runner_is_not_contained()
    {
        File.WriteAllText(Path.Combine(folder, "keep.txt"), "keep-content");
        var handler = new Handler();
        var result = await RunAsync($$"""
            Get-Content '{{folder}}\keep.txt'
            Set-Content -Path '{{folder}}\written.txt' -Value 'x'
            Add-Content -Path '{{folder}}\keep.txt' -Value 'x'
            Get-ChildItem '{{folder}}'
            Test-Path '{{folder}}\keep.txt'
            New-Item -Path '{{folder}}\made' -ItemType Directory
            Remove-Item '{{folder}}\keep.txt'
            Copy-Item '{{folder}}\keep.txt' '{{folder}}\copy.txt'
            Move-Item '{{folder}}\keep.txt' '{{folder}}\moved.txt'
            'finished'
            """, handler);

        result.Outcome.Should().Be(ScriptRunOutcome.CompletedWithErrors);
        result.Output.Should().NotContain("keep-content").And.Contain("finished");
        result.Output.Split('\n').Count(line => line.EndsWith(
            "Scripts can't use files or folders yet. Kora needs a locked-down runner first.", StringComparison.Ordinal)).Should().Be(9);
        handler.Reviews.Single().Resources.Should().BeEmpty();
        handler.Requests.Should().BeEmpty();
        Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).Should().Equal("keep.txt");
        File.ReadAllText(Path.Combine(folder, "keep.txt")).Should().Be("keep-content");
    }

    [Fact]
    public async Task The_review_lists_the_programs_and_websites_it_found_and_ignores_file_paths()
    {
        File.WriteAllText(Path.Combine(folder, "built.txt"), "built-content");
        var handler = new Handler(_ => ScriptAccessDecision.Denied);
        var result = await RunAsync($$"""
            Get-Content '{{folder}}\listed.txt'
            Invoke-WebRequest -Uri 'https://example.com/some/page?token=abc'
            Start-KoraProgram -FilePath 'C:\Windows\System32\cmd.exe' -ArgumentList '/c', 'exit'
            Invoke-KoraSessionAction -Action Lock
            $name = 'bu' + 'ilt.txt'
            Get-Content (Join-Path '{{folder}}' $name)
            """, handler);

        var review = handler.Reviews.Should().ContainSingle().Subject;
        review.Resources.Select(item => (item.Resource.Kind, item.Resource.Target, item.Operation)).Should().Equal(
            (ScriptResourceKind.WebAddress, "https://example.com", ScriptOperation.Contact),
            (ScriptResourceKind.Program, @"C:\Windows\System32\cmd.exe", ScriptOperation.Run));
        review.Actions.Should().Equal(FixedSessionAction.Lock);
        review.Problems.Should().BeEmpty();
        handler.Requests.Select(item => item.Resource.Target).Should().Equal("https://example.com", @"C:\Windows\System32\cmd.exe");
        handler.Actions.Should().Equal(FixedSessionAction.Lock);
        result.Output.Should().NotContain("built-content");
        result.Output.Should().Contain("Kora didn't allow this script to contact https://example.com.");
        result.Output.Should().Contain(@"Kora didn't allow this script to run C:\Windows\System32\cmd.exe.");
        result.Output.Should().Contain("Scripts can't use files or folders yet.");
    }

    [Fact]
    public async Task Declining_the_review_or_a_script_with_mistakes_runs_nothing()
    {
        var target = Path.Combine(folder, "never.txt");
        var declined = new Handler { Review = false };
        (await RunAsync($"Set-Content -Path '{target}' -Value 'x'", declined)).Outcome.Should().Be(ScriptRunOutcome.Declined);
        declined.Reviews.Should().ContainSingle();
        declined.Requests.Should().BeEmpty();

        var invalid = new Handler();
        var result = await RunAsync($"Set-Content -Path '{target}' -Value 'x'\nif (", invalid);
        result.Outcome.Should().Be(ScriptRunOutcome.Invalid);
        result.Problems.Should().NotBeEmpty().And.OnlyContain(problem => problem.Line >= 2);
        invalid.Reviews.Should().BeEmpty();
        File.Exists(target).Should().BeFalse();
    }

    [Fact]
    public async Task Programs_and_websites_run_only_when_allowed()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var port = ((IPEndPoint)server.LocalEndpoint).Port;
        var served = ServeOnceAsync(server, "{\"greeting\":\"hello from the test server\"}");
        var handler = new Handler();
        var result = await RunAsync($$"""
            (Start-KoraProgram -FilePath 'C:\Windows\System32\cmd.exe' -ArgumentList '/c', 'echo program-ran').Output.Trim()
            (Invoke-RestMethod -Uri 'http://127.0.0.1:{{port}}/data').greeting
            """, handler);
        await served;

        result.Outcome.Should().Be(ScriptRunOutcome.Completed, result.Output);
        result.Output.Split('\n').Should().Contain(["program-ran", "hello from the test server"]);
        handler.Requests.Select(item => (item.Resource.Kind, item.Resource.Target)).Should().Equal(
            (ScriptResourceKind.Program, @"C:\Windows\System32\cmd.exe"),
            (ScriptResourceKind.WebAddress, $"http://127.0.0.1:{port}"));
    }

    [Fact]
    public async Task Session_actions_are_only_requested_and_each_asks_for_its_own_action()
    {
        var refused = new Handler { AcceptActions = false };
        var result = await RunAsync("Invoke-KoraSessionAction -Action Shutdown", refused);
        result.Outcome.Should().Be(ScriptRunOutcome.CompletedWithErrors);
        result.Output.Should().Contain("Kora can't do that from this script.");
        refused.Actions.Should().Equal(FixedSessionAction.Shutdown);

        foreach (var expected in new[] { FixedSessionAction.Lock, FixedSessionAction.Shutdown, FixedSessionAction.Restart })
        {
            var handler = new Handler();
            var run = await RunAsync("Invoke-KoraSessionAction -Action " + expected, handler);
            run.Outcome.Should().Be(ScriptRunOutcome.Completed, run.Output);
            handler.Actions.Should().Equal(expected);
            handler.Reviews.Single().Actions.Should().Equal(expected);
        }
    }

    [Fact]
    public async Task Output_is_bounded_and_the_time_limit_stops_a_run()
    {
        var large = await RunAsync("'x' * 200000", new Handler());
        large.Outcome.Should().Be(ScriptRunOutcome.Completed);
        large.Truncated.Should().BeTrue();
        large.Output.Length.Should().BeLessThanOrEqualTo(ScriptRunResult.MaximumOutputLength);

        var watch = Stopwatch.StartNew();
        var slow = await RunAsync("'started'; Start-Sleep -Seconds 60; 'finished'", new Handler(), TimeSpan.FromSeconds(3));
        slow.Outcome.Should().Be(ScriptRunOutcome.TimedOut);
        slow.Output.Should().Be("started");
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task Cancelling_stops_and_joins_the_script_and_the_programs_it_started()
    {
        var started = DateTime.Now.AddSeconds(-1);
        using var cancellation = new CancellationTokenSource();
        var handler = new Handler(request =>
        {
            if (request.Resource.Kind == ScriptResourceKind.Program) { cancellation.CancelAfter(TimeSpan.FromSeconds(3)); }
            return ScriptAccessDecision.Allowed;
        });
        var host = Host();
        var watch = Stopwatch.StartNew();
        using var activity = Activity();
        var running = host.RunAsync(new("Cancellation",
            "Start-KoraProgram -FilePath 'C:\\Windows\\System32\\PING.EXE' -ArgumentList '-n', '120', '127.0.0.1'",
            TimeSpan.FromMinutes(5)), handler, cancellation.Token);
        await ((Func<Task>)(async () => await running)).Should().ThrowAsync<OperationCanceledException>();
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(60));
        host.IsQuiescent.Should().BeTrue();
        Process.GetProcessesByName("PING").Where(process => StartedAfter(process, started)).Should().BeEmpty();

        var cancelRun = new Handler(_ => ScriptAccessDecision.CancelRun);
        var stopped = await RunAsync("'before'; Invoke-WebRequest -Uri 'https://example.com'; 'after'", cancelRun);
        stopped.Outcome.Should().Be(ScriptRunOutcome.Cancelled);
        stopped.Output.Should().Be("before");
    }

    [Fact]
    public async Task No_ready_powershell_means_unavailable_and_nothing_starts()
    {
        using var activity = Activity();
        var host = new WindowsScriptHost(new MissingRuntime(), TimeProvider.System, NullLogger<WindowsScriptHost>.Instance, folder);
        var handler = new Handler();
        (await host.RunAsync(new("Missing", "'hello'", TimeSpan.FromSeconds(30)), handler, TestContext.Current.CancellationToken))
            .Outcome.Should().Be(ScriptRunOutcome.Unavailable);
        handler.Reviews.Should().BeEmpty();
        host.IsQuiescent.Should().BeTrue();
        host.ImplementationDigest.Should().HaveLength(64);
    }

    public WindowsScriptHostTests() => ActivitySource.AddActivityListener(listener);

    public void Dispose()
    {
        listener.Dispose();
        try { Directory.Delete(folder, recursive: true); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    private static HostActivity Activity() =>
        HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Tool);

    private WindowsScriptHost Host() =>
        new(new WindowsPowerShellSetupService(), TimeProvider.System, NullLogger<WindowsScriptHost>.Instance, folder);

    private async Task<ScriptRunResult> RunAsync(string script, Handler handler, TimeSpan? limit = null)
    {
        using var activity = Activity();
        var host = Host();
        var result = await host.RunAsync(new("Test script", script, limit ?? TimeSpan.FromMinutes(2)), handler,
            TestContext.Current.CancellationToken);
        host.IsQuiescent.Should().BeTrue();
        return result;
    }

    private static bool StartedAfter(Process process, DateTime instant)
    {
        try { return process.StartTime >= instant; }
        catch (InvalidOperationException) { return false; }
        finally { process.Dispose(); }
    }

    private static async Task ServeOnceAsync(TcpListener listener, string json)
    {
        using var client = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
        var stream = client.GetStream();
        var buffer = new byte[4096];
        var request = new StringBuilder();
        while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer, TestContext.Current.CancellationToken);
            if (read == 0) { break; }
            request.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }
        var body = Encoding.UTF8.GetBytes(json);
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head, TestContext.Current.CancellationToken);
        await stream.WriteAsync(body, TestContext.Current.CancellationToken);
    }

    private sealed class Handler(Func<ScriptAccessRequest, ScriptAccessDecision>? decide = null) : IScriptRunHandler
    {
        private readonly Func<ScriptAccessRequest, ScriptAccessDecision> decide = decide ?? (_ => ScriptAccessDecision.Allowed);
        internal bool Review { get; init; } = true;
        internal bool AcceptActions { get; init; } = true;
        internal List<ScriptStaticReview> Reviews { get; } = [];
        internal List<ScriptAccessRequest> Requests { get; } = [];
        internal List<FixedSessionAction> Actions { get; } = [];

        public Task<bool> ReviewAsync(ScriptStaticReview review, CancellationToken cancellationToken)
        {
            Reviews.Add(review);
            return Task.FromResult(Review);
        }

        public Task<ScriptAccessDecision> RequestAccessAsync(ScriptAccessRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(decide(request));
        }

        public Task<bool> RequestSessionActionAsync(FixedSessionAction action, CancellationToken cancellationToken)
        {
            Actions.Add(action);
            return Task.FromResult(AcceptActions);
        }
    }

    private sealed class MissingRuntime : IPowerShellRuntimeLocator
    {
        public ValueTask<string?> FindReadyExecutableAsync(CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);
    }
}
