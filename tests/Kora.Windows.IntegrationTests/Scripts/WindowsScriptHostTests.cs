using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

using AwesomeAssertions;

using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Scripts;
using Kora.Windows.Dependencies;
using Kora.Windows.Scripts;
using Kora.Windows.Skills;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Scripts;

/// <summary>Runs real PowerShell 7 through Kora's restricted script host; permission answers come from a fake handler.</summary>
[Collection("Host tracing")]
public sealed class WindowsScriptHostTests : IDisposable
{
    [Fact]
    public async Task Cancellation_keeps_exact_partial_user_output_but_does_not_complete_before_join()
    {
        using var activity = Activity();
        using var cancellation = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var process = new ProtocolProcess("partial-output")
        {
            Join = async () =>
            {
                entered.TrySetResult();
                await released.Task.WaitAsync(TestContext.Current.CancellationToken);
            },
        };
        ContainedScriptHostProfile? profile = null;
        var host = new WindowsScriptHost(new MissingRuntime(), TimeProvider.System, NullLogger<WindowsScriptHost>.Instance,
            folder, () => profile, (_, _) => process);
        profile = new("synthetic-no-image", new('a', 64), "synthetic-no-container", host.ImplementationDigest);
        var handler = new Handler
        {
            File = _ =>
            {
                cancellation.Cancel();
                return Task.FromResult(ScriptFileResult.Unavailable);
            },
        };
        var running = host.RunAsync(new("Partial", "'synthetic'", TimeSpan.FromSeconds(10)), handler, cancellation.Token);
        try
        {
            await entered.Task.WaitAsync(TestContext.Current.CancellationToken);
            running.IsCompleted.Should().BeFalse();
            host.IsQuiescent.Should().BeFalse();
        }
        finally { released.TrySetResult(); }
        var failure = await FluentActions.Awaiting(() => running).Should().ThrowAsync<ScriptRunCanceledException>();
        failure.Which.Result.Output.Should().Be("before cancellation\nError: failed item");
        failure.Which.Result.Outcome.Should().Be(ScriptRunOutcome.Cancelled);
        failure.Which.CancellationToken.Should().Be(cancellation.Token);
        failure.Which.ToString().Should().NotContain("failed item");
        host.IsQuiescent.Should().BeTrue();
        process.Joined.Should().BeTrue();
        process.Disposed.Should().BeTrue();
    }

    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    private readonly string folder = Directory.CreateDirectory(
        Path.Combine(AppContext.BaseDirectory, "script-host-" + Guid.NewGuid().ToString("N"))).FullName;

    [Fact]
    public async Task File_cmdlets_execute_only_host_operations_at_a_faked_containment_seam()
    {
        // This proves actual CLM cmdlet plumbing, not OS containment. The handler has no real file grants.
        using var activity = Activity();
        var executable = await Setup().FindReadyExecutableAsync(TestContext.Current.CancellationToken)
            ?? throw new InvalidOperationException("The maintained interpreter fixture requires PowerShell.");
        var process = new InterpreterAtFakeContainmentSeam(executable, folder);
        ContainedScriptHostProfile? profile = null;
        var host = new WindowsScriptHost(new MissingRuntime(), TimeProvider.System, NullLogger<WindowsScriptHost>.Instance,
            folder, () => profile, (_, _) => process);
        profile = new(executable, new('a', 64), "synthetic-no-container", host.ImplementationDigest);
        var a = Path.Combine(folder, "a.txt");
        var b = Path.Combine(folder, "b.txt");
        var c = Path.Combine(folder, "c.txt");
        var memory = new Dictionary<string, string>(StringComparer.Ordinal);
        var requests = new List<ScriptFileRequest>();
        var handler = new Handler
        {
            File = request =>
            {
                requests.Add(request);
                switch (request.Operation)
                {
                    case ScriptFileOperation.Write: memory[request.Path] = request.Content; break;
                    case ScriptFileOperation.Append: memory[request.Path] += request.Content; break;
                    case ScriptFileOperation.Read: return Task.FromResult(new ScriptFileResult(true, "", memory[request.Path]));
                    case ScriptFileOperation.List:
                        request.OnlyFiles.Should().BeTrue();
                        request.Filter.Should().Be("*.txt");
                        return Task.FromResult(new ScriptFileResult(true, "", Entries: [new(a, false)]));
                    case ScriptFileOperation.Exists: return Task.FromResult(new ScriptFileResult(true, "", Exists: memory.ContainsKey(request.Path)));
                    case ScriptFileOperation.Create: request.TargetKind.Should().Be(Kora.Core.Authorization.FileAccess.FileAccessTargetKind.Folder); break;
                    case ScriptFileOperation.Copy: memory[request.Destination!] = memory[request.Path]; break;
                    case ScriptFileOperation.Move:
                        memory[request.Destination!] = memory[request.Path];
                        memory.Remove(request.Path);
                        break;
                    case ScriptFileOperation.Delete: memory.Remove(request.Path); break;
                }
                return Task.FromResult(new ScriptFileResult(true, ""));
            },
        };
        var result = await host.RunAsync(new("Plumbing", $$"""
            Set-Content '{{a}}' 'hello' -NoNewline
            Add-Content '{{a}}' ' world' -NoNewline
            Get-Content '{{a}}' -Raw
            (Get-ChildItem '{{folder}}' -File -Filter '*.txt').Name
            Test-Path '{{a}}' -PathType Leaf
            New-Item '{{folder}}\new-folder' -ItemType Directory
            Copy-Item '{{a}}' '{{b}}'
            Move-Item '{{b}}' '{{c}}'
            Remove-Item '{{c}}'
            try { [System.IO.File]::WriteAllText('{{a}}', 'bypass') } catch { 'bypass blocked' }
            """, TimeSpan.FromSeconds(30)), handler, TestContext.Current.CancellationToken);

        result.Outcome.Should().Be(ScriptRunOutcome.Completed, result.Output);
        result.Output.Split('\n').Should().Contain(["hello world", "a.txt", "True", "bypass blocked"]);
        requests.Select(request => request.Operation).Should().Equal(ScriptFileOperation.Write, ScriptFileOperation.Append,
            ScriptFileOperation.Read, ScriptFileOperation.List, ScriptFileOperation.Exists, ScriptFileOperation.Create,
            ScriptFileOperation.Copy, ScriptFileOperation.Move, ScriptFileOperation.Delete);
        memory.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>(a, "hello world"));
        Directory.EnumerateFileSystemEntries(folder).Should().BeEmpty("the interpreter has no direct filesystem effect");
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("nonce")]
    [InlineData("replay")]
    public async Task Contained_protocol_binds_file_requests_to_one_run_and_rejects_forged_or_repeated_messages(string fault)
    {
        using var activity = Activity();
        var process = new ProtocolProcess(fault);
        ContainedScriptHostProfile? profile = null;
        var host = new WindowsScriptHost(new MissingRuntime(), TimeProvider.System, NullLogger<WindowsScriptHost>.Instance,
            folder, () => profile, (_, _) => process);
        profile = new("synthetic-no-image", new('a', 64), "synthetic-no-container", host.ImplementationDigest);
        var effects = 0;
        var handler = new Handler
        {
            File = request =>
            {
                request.Content.Should().Be("broker-only");
                effects++;
                return Task.FromResult(new ScriptFileResult(true, ""));
            },
        };
        var result = await host.RunAsync(new("Contained", "'synthetic'", TimeSpan.FromSeconds(10)), handler, TestContext.Current.CancellationToken);
        result.Outcome.Should().Be(fault.Length == 0 ? ScriptRunOutcome.Completed : ScriptRunOutcome.Failed);
        effects.Should().Be(string.Equals(fault, "nonce", StringComparison.Ordinal) ? 0 : 1);
        handler.FileRegistrations.Should().Be(1);
        process.Joined.Should().BeTrue();
        process.Disposed.Should().BeTrue();
        host.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task Contained_startup_failure_retains_the_host_slot_until_the_partial_process_physically_joins()
    {
        using var activity = Activity();
        var process = new ProtocolProcess("") { FailStart = true };
        var joinEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var joinReleased = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        process.Join = async () =>
        {
            joinEntered.TrySetResult();
            await joinReleased.Task.WaitAsync(TestContext.Current.CancellationToken);
        };
        ContainedScriptHostProfile? profile = null;
        var host = new WindowsScriptHost(new MissingRuntime(), TimeProvider.System, NullLogger<WindowsScriptHost>.Instance,
            folder, () => profile, (_, _) => process);
        profile = new("synthetic-no-image", new('a', 64), "synthetic-no-container", host.ImplementationDigest);
        var handler = new Handler();
        var running = host.RunAsync(new("Contained", "'synthetic'", TimeSpan.FromSeconds(10)), handler, TestContext.Current.CancellationToken);
        try
        {
            await joinEntered.Task.WaitAsync(TestContext.Current.CancellationToken);
            host.IsQuiescent.Should().BeFalse();
            running.IsCompleted.Should().BeFalse();
            handler.FileRegistrations.Should().Be(0);
        }
        finally { joinReleased.TrySetResult(); }
        await FluentActions.Awaiting(() => running).Should().ThrowAsync<IOException>();
        process.Joined.Should().BeTrue();
        host.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task Retirement_of_the_contained_profile_suppresses_the_file_reply_and_physically_joins()
    {
        using var activity = Activity();
        var process = new ProtocolProcess("");
        ContainedScriptHostProfile? profile = null;
        var host = new WindowsScriptHost(new MissingRuntime(), TimeProvider.System, NullLogger<WindowsScriptHost>.Instance,
            folder, () => profile, (_, _) => process);
        profile = new("synthetic-no-image", new('a', 64), "synthetic-no-container", host.ImplementationDigest);
        var handler = new Handler
        {
            File = _ =>
            {
                profile = null;
                return Task.FromResult(new ScriptFileResult(true, "", "not disclosed"));
            },
        };
        var result = await host.RunAsync(new("Contained", "'synthetic'", TimeSpan.FromSeconds(10)), handler, TestContext.Current.CancellationToken);
        result.Outcome.Should().Be(ScriptRunOutcome.Failed);
        process.FileReplies.Should().Be(0);
        process.Joined.Should().BeTrue();
        process.Disposed.Should().BeTrue();
        host.IsQuiescent.Should().BeTrue();
    }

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
            try { Invoke-KoraSessionAction -Action Lock } catch { 'session action blocked' }
            $ExecutionContext.SessionState.LanguageMode
            """, handler);

        result.Output.Should().NotContain("top-secret-content").And.NotContain("native-ran");
        result.Output.Split('\n').Should().Contain(["dotnet blocked", "add-type blocked", "com blocked", "native blocked",
            "native path blocked", "provider blocked", "provider variable: []", "environment: []", "parallel blocked",
            "import blocked", "language blocked", "script block blocked", "session action blocked", "ConstrainedLanguage"]);
        handler.Requests.Should().BeEmpty("scripts have no way to ask Kora to lock, shut down or restart the computer");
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
        using var unreachable = ReserveRefusingLoopbackPort(out var port);
        var website = $"https://127.0.0.1:{port}";
        var handler = new Handler(_ => ScriptAccessDecision.Denied);
        var result = await RunAsync($$"""
            Get-Content '{{folder}}\listed.txt'
            Invoke-WebRequest -Uri '{{website}}/some/page?token=abc'
            Start-KoraProgram -FilePath 'C:\Windows\System32\cmd.exe' -ArgumentList '/c', 'exit'
            $name = 'bu' + 'ilt.txt'
            Get-Content (Join-Path '{{folder}}' $name)
            """, handler);

        var review = handler.Reviews.Should().ContainSingle().Subject;
        review.Resources.Select(item => (item.Resource.Kind, item.Resource.Target, item.Operation)).Should().Equal(
            (ScriptResourceKind.WebAddress, website, ScriptOperation.Contact),
            (ScriptResourceKind.Program, @"C:\Windows\System32\cmd.exe", ScriptOperation.Run));
        review.Problems.Should().BeEmpty();
        handler.Requests.Select(item => item.Resource.Target).Should().Equal(website, @"C:\Windows\System32\cmd.exe");
        result.Output.Should().NotContain("built-content");
        result.Output.Should().Contain($"Kora didn't allow this script to contact {website}.");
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
        using var serving = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        serving.CancelAfter(TimeSpan.FromMinutes(2));
        var served = ServeOnceAsync(server, "{\"greeting\":\"hello from the test server\"}", serving.Token);
        var handler = new Handler();
        ScriptRunResult result;
        try
        {
            result = await RunAsync($$"""
                (Start-KoraProgram -FilePath 'C:\Windows\System32\cmd.exe' -ArgumentList '/c', 'echo program-ran').Output.Trim()
                (Invoke-RestMethod -Uri 'http://127.0.0.1:{{port}}/data').greeting
                """, handler);
        }
        catch (Exception original)
        {
            var fault = await StopServingAsync(served, serving);
            if (fault is not null) { throw new AggregateException(original, fault); }
            throw;
        }

        if (result.Outcome != ScriptRunOutcome.Completed)
        {
            // A run that never reached the server must not leave it waiting for a client.
            var fault = await StopServingAsync(served, serving);
            result.Outcome.Should().Be(ScriptRunOutcome.Completed, $"{result.Output} (server: {fault?.Message ?? "stopped"})");
        }
        await JoinServingAsync(served);

        result.Outcome.Should().Be(ScriptRunOutcome.Completed, result.Output);
        result.Output.Split('\n').Should().Contain(["program-ran", "hello from the test server"]);
        handler.Requests.Select(item => (item.Resource.Kind, item.Resource.Target)).Should().Equal(
            (ScriptResourceKind.Program, @"C:\Windows\System32\cmd.exe"),
            (ScriptResourceKind.WebAddress, $"http://127.0.0.1:{port}"));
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

        using var unreachable = ReserveRefusingLoopbackPort(out var port);
        var website = $"https://127.0.0.1:{port}";
        var cancelRun = new Handler(_ => ScriptAccessDecision.CancelRun);
        var stopped = await RunAsync($"'before'; Invoke-WebRequest -Uri '{website}/page?token=abc'; 'after'", cancelRun);
        stopped.Outcome.Should().Be(ScriptRunOutcome.Cancelled);
        stopped.Output.Should().Be("before");
        cancelRun.Requests.Select(item => (item.Resource.Kind, item.Resource.Target)).Should().Equal(
            (ScriptResourceKind.WebAddress, website));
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

#if DEBUG
    // Debug builds verify PowerShell only under host recovery tracking, as the desktop owner provides.
    // The marker sits beside the test folder because tests assert that folder's exact contents.
    private readonly Kora.Windows.Coordination.DebugOwnerRecovery recovery;

    public WindowsScriptHostTests()
    {
        ActivitySource.AddActivityListener(listener);
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        recovery = new(RecoveryMarker, identity.User!.Value, Kora.Windows.Coordination.DebugOwnerRecovery.CurrentOwner());
        recovery.Begin();
    }

    private string RecoveryMarker => folder + ".recovery";

    private WindowsPowerShellSetupService Setup() => new(recovery);

    // Fails when PowerShell verification work was not joined, as the owner's clean release would.
    private void EndRecovery()
    {
        try { recovery.End(safelyDisposed: true); }
        finally { File.Delete(RecoveryMarker + ".debug-recovery"); }
    }
#else
    public WindowsScriptHostTests() => ActivitySource.AddActivityListener(listener);

    private static WindowsPowerShellSetupService Setup() => new();

    private static void EndRecovery()
    {
    }
#endif

    public void Dispose()
    {
        listener.Dispose();
        try { EndRecovery(); }
        finally
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }

    private static HostActivity Activity() =>
        HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Tool);

    private WindowsScriptHost Host() =>
        new(Setup(), TimeProvider.System, NullLogger<WindowsScriptHost>.Instance, folder);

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

    private static async Task ServeOnceAsync(TcpListener listener, string json, CancellationToken cancellationToken)
    {
        using var client = await listener.AcceptTcpClientAsync(cancellationToken);
        var stream = client.GetStream();
        var buffer = new byte[4096];
        var request = new StringBuilder();
        while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0) { break; }
            request.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }
        var body = Encoding.UTF8.GetBytes(json);
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head, cancellationToken);
        await stream.WriteAsync(body, cancellationToken);
    }

    // Cancels and joins the server; returns any fault other than the requested cancellation.
    private static async Task<Exception?> StopServingAsync(Task served, CancellationTokenSource serving)
    {
        await serving.CancelAsync();
        try
        {
            await served;
            return null;
        }
        catch (OperationCanceledException) when (serving.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private static async Task JoinServingAsync(Task served)
    {
        try { await served; }
        catch (OperationCanceledException exception) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The loopback test server didn't finish serving within its time limit.", exception);
        }
    }

    // A bound but non-listening loopback socket owns a port that refuses connections, so a policy
    // regression can't reach any other party or service.
    private static Socket ReserveRefusingLoopbackPort(out int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            port = ((IPEndPoint)socket.LocalEndPoint!).Port;
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private sealed class Handler(Func<ScriptAccessRequest, ScriptAccessDecision>? decide = null) : IScriptRunHandler
    {
        private readonly Func<ScriptAccessRequest, ScriptAccessDecision> decide = decide ?? (_ => ScriptAccessDecision.Allowed);
        internal bool Review { get; init; } = true;
        internal List<ScriptStaticReview> Reviews { get; } = [];
        internal List<ScriptAccessRequest> Requests { get; } = [];
        internal Func<ScriptFileRequest, Task<ScriptFileResult>>? File { get; init; }
        internal int FileRegistrations { get; private set; }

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
        public Task BeginFileAccessAsync(CancellationToken cancellationToken, Action<bool>? waitingForAnswer = null)
        {
            FileRegistrations++;
            return Task.CompletedTask;
        }
        public Task<ScriptFileResult> RequestFileAsync(ScriptFileRequest request, CancellationToken cancellationToken) =>
            File?.Invoke(request) ?? Task.FromResult(ScriptFileResult.Denied);
    }

    private sealed class InterpreterAtFakeContainmentSeam(string executable, string workingDirectory) : IContainedPowerShellProcess
    {
        private ScriptHostProcess? process;
        public Stream Input => process!.Input.BaseStream;
        public Stream Output => process!.Output.BaseStream;
        public Stream Error => process!.Error.BaseStream;
        public Task StartAsync(Func<bool> current, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!current()) { throw new InvalidOperationException("The synthetic invocation retired."); }
            process = ScriptHostProcess.Start(executable, workingDirectory);
            return Task.CompletedTask;
        }
        public void Stop() => process!.Stop();
        public Task<int> JoinAsync() => process!.JoinAsync();
        public ValueTask DisposeAsync() => process!.DisposeAsync();
    }

    private sealed class ProtocolProcess : IContainedPowerShellProcess
    {
        internal int FileReplies { get; private set; }
        private readonly Incoming input;
        private readonly QueuedStream output = new();
        private readonly MemoryStream error = new();
        private readonly string fault;
        private string nonce = "";
        internal ProtocolProcess(string fault)
        {
            this.fault = fault;
            input = new(Receive);
        }

        internal bool FailStart { get; init; }
        internal Func<Task>? Join { get; set; }
        internal bool Joined { get; private set; }
        internal bool Disposed { get; private set; }
        public Stream Input => input;
        public Stream Output => output;
        public Stream Error => error;
        public Task StartAsync(Func<bool> current, CancellationToken cancellationToken) =>
            FailStart ? Task.FromException(new IOException("synthetic startup failure")) : Task.CompletedTask;
        public void Stop() => output.End();
        public async Task<int> JoinAsync()
        {
            if (Join is not null) { await Join(); }
            Joined = true;
            return 0;
        }
        public ValueTask DisposeAsync()
        {
            Disposed = true;
            input.Dispose();
            output.Dispose();
            error.Dispose();
            return ValueTask.CompletedTask;
        }
        private void Receive(string line)
        {
            if (!line.StartsWith('{')) { return; }
            using var message = JsonDocument.Parse(line);
            var root = message.RootElement;
            switch (root.GetProperty("type").GetString())
            {
                case "script":
                    nonce = root.GetProperty("nonce").GetString()!;
                    output.Send(JsonSerializer.Serialize(new { type = "review", nonce, resources = Array.Empty<object>(), problems = Array.Empty<object>() }));
                    break;
                case "start":
                    if (string.Equals(fault, "partial-output", StringComparison.Ordinal))
                    {
                        output.Send(JsonSerializer.Serialize(new { type = "output", nonce, text = "before cancellation" }));
                        output.Send(JsonSerializer.Serialize(new { type = "error", nonce, text = "failed item" }));
                    }
                    SendFile();
                    break;
                case "file-result":
                    FileReplies++;
                    if (string.Equals(fault, "replay", StringComparison.Ordinal)) { SendFile(); }
                    else { output.Send(JsonSerializer.Serialize(new { type = "done", nonce, ok = true })); }
                    break;
            }
        }
        private void SendFile() => output.Send(JsonSerializer.Serialize(new
        {
            type = "file", nonce = string.Equals(fault, "nonce", StringComparison.Ordinal) ? "foreign" : nonce, id = 1,
            request = new ScriptFileRequest(ScriptFileOperation.Write, @"C:\Data\a.txt", Content: "broker-only"),
        }));

        private sealed class Incoming(Action<string> receive) : MemoryStream
        {
            public override Task FlushAsync(CancellationToken cancellationToken)
            {
                var line = Encoding.UTF8.GetString(ToArray()).TrimEnd('\r', '\n');
                SetLength(0);
                Position = 0;
                if (line.Length != 0) { receive(line); }
                return Task.CompletedTask;
            }
        }

        private sealed class QueuedStream : Stream
        {
            private readonly Channel<byte[]> channel = Channel.CreateUnbounded<byte[]>();
            private byte[] current = [];
            private int offset;
            internal void Send(string message) => channel.Writer.TryWrite(Encoding.UTF8.GetBytes(message + "\n"));
            internal void End() => channel.Writer.TryComplete();
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                if (offset == current.Length)
                {
                    if (!await channel.Reader.WaitToReadAsync(cancellationToken)) { return 0; }
                    current = await channel.Reader.ReadAsync(cancellationToken);
                    offset = 0;
                }
                var size = Math.Min(buffer.Length, current.Length - offset);
                current.AsMemory(offset, size).CopyTo(buffer);
                offset += size;
                return size;
            }
        }
    }

    private sealed class MissingRuntime : IPowerShellRuntimeLocator
    {
        public ValueTask<string?> FindReadyExecutableAsync(CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);
    }
}
