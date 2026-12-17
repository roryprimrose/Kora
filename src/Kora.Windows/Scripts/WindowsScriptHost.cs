using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kora.Core.Diagnostics;
using Kora.Core.Scripts;
using Kora.Core.Authorization.FileAccess;
using Kora.Windows.Dependencies;
using Kora.Windows.Skills;

using Microsoft.Extensions.Logging;

namespace Kora.Windows.Scripts;

/// <summary>
/// Runs reviewed PowerShell in Kora's restricted session (see ScriptHostBootstrap.ps1) using the PowerShell 7
/// that Readiness reports, answering every permission request over the process's private standard streams.
/// Script text and output never reach diagnostics.
/// </summary>
public sealed partial class WindowsScriptHost : IScriptHost
{
    private const int MaximumLineCharacters = 1_048_576;
    private const int MaximumErrorCharacters = 65_536;
    private static readonly Lazy<string> Bootstrap = new(LoadBootstrap);
    private readonly IPowerShellRuntimeLocator runtime;
    private readonly TimeProvider time;
    private readonly ILogger<WindowsScriptHost> logger;
    private readonly string workingDirectory;
    private readonly Func<ContainedScriptHostProfile?> containedProfile;
    private readonly Func<ContainedScriptHostProfile, string, IContainedPowerShellProcess> containedLaunch;
    private int running;

    public WindowsScriptHost(IPowerShellRuntimeLocator runtime, TimeProvider time, ILogger<WindowsScriptHost> logger)
        : this(runtime, time, logger, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) { }

    internal WindowsScriptHost(IPowerShellRuntimeLocator runtime, TimeProvider time, ILogger<WindowsScriptHost> logger,
        string workingDirectory, Func<ContainedScriptHostProfile?>? containedProfile = null,
        Func<ContainedScriptHostProfile, string, IContainedPowerShellProcess>? containedLaunch = null)
    {
        this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        this.time = time ?? throw new ArgumentNullException(nameof(time));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.workingDirectory = Path.GetFullPath(workingDirectory);
        this.containedProfile = containedProfile ?? (static () => null);
        this.containedLaunch = containedLaunch ?? (static (profile, bootstrap) => ContainedPowerShellProcess.Create(profile.ProcessProfile, bootstrap));
    }

    public string ImplementationDigest { get; } =
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Bootstrap.Value)));

    public bool IsQuiescent => Volatile.Read(ref running) == 0;

    public async Task<ScriptRunResult> RunAsync(ScriptRunDefinition script, IScriptRunHandler handler,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(handler);
        cancellationToken.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0)
        { throw new InvalidOperationException("Another script is still running. Wait for it to finish, then try again."); }
        var release = true;
        using var activity = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Runtime);
        try
        {
            var admittedProfile = containedProfile();
            if (admittedProfile is not null && !string.Equals(admittedProfile.ImplementationDigest, ImplementationDigest, StringComparison.Ordinal))
            { throw new InvalidOperationException("Contained script admission belongs to a different bridge implementation."); }
            var executable = admittedProfile is null ? await runtime.FindReadyExecutableAsync(cancellationToken).ConfigureAwait(false) : admittedProfile.Executable;
            if (executable is null)
            {
                activity.Complete(HostOperationOutcome.Failed);
                return new(ScriptRunOutcome.Unavailable);
            }
            var process = admittedProfile is null ? ScriptHostProcess.Start(executable, workingDirectory)
                : ScriptHostProcess.CreateContained(admittedProfile, containedLaunch);
            ScriptRunResult result;
            try
            {
                if (admittedProfile is not null)
                {
                    await process.StartContainedAsync(() => containedProfile() == admittedProfile && !cancellationToken.IsCancellationRequested,
                        cancellationToken).ConfigureAwait(false);
                    if (containedProfile() != admittedProfile)
                    { throw new InvalidOperationException("Contained script admission retired during startup."); }
                }
                result = await new Run(this, process, script, handler, admittedProfile).ExecuteAsync(cancellationToken).ConfigureAwait(false);
            }
            finally { release = await JoinAsync(process).ConfigureAwait(false); }
            if (!release)
            { throw new IOException("Kora couldn't confirm that the script and the programs it started have stopped."); }
            RunFinished(logger, result.Outcome);
            activity.Complete(result.Outcome == ScriptRunOutcome.Completed ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            return result;
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch
        {
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
        finally
        {
            if (release) { Volatile.Write(ref running, 0); }
        }
    }

    // A failed join keeps the host busy: Kora can't claim the script or the programs it started have stopped.
    private async Task<bool> JoinAsync(ScriptHostProcess process)
    {
        try
        {
            await process.DisposeAsync().ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (exception is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            JoinFailed(logger, exception);
            return false;
        }
    }

    private static string LoadBootstrap()
    {
        using var stream = typeof(WindowsScriptHost).Assembly.GetManifestResourceStream("Kora.Windows.Scripts.ScriptHostBootstrap.ps1")
            ?? throw new InvalidDataException("Kora's script host bootstrap is missing.");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
        return reader.ReadToEnd();
    }

    /// <summary>One process's protocol, clocks and bounded output.</summary>
    private sealed class Run(WindowsScriptHost owner, ScriptHostProcess process, ScriptRunDefinition script, IScriptRunHandler handler,
        ContainedScriptHostProfile? profile)
    {
        private readonly string nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        private readonly StringBuilder output = new();
        private readonly char[] buffer = new char[4096];
        private readonly StringBuilder pending = new();
        private int bufferStart;
        private int bufferEnd;
        private long next = 1;
        private bool truncated;
        private TimeSpan remaining = script.TimeLimit;
        private long? clockStarted;

        internal async Task<ScriptRunResult> ExecuteAsync(CancellationToken cancellationToken)
        {
            using var limit = new CancellationTokenSource(Timeout.InfiniteTimeSpan, owner.time);
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
            var errors = DrainErrorsAsync();
            ScriptRunResult? result;
            try
            {
                using var stop = lifetime.Token.Register(Stop);
                result = await ConverseAsync(limit, lifetime.Token).ConfigureAwait(false);
            }
            finally
            {
                Stop();
                await errors.ConfigureAwait(false);
            }
            if (result is not null) { return result; }
            if (cancellationToken.IsCancellationRequested)
            { throw new ScriptRunCanceledException(Result(ScriptRunOutcome.Cancelled), cancellationToken); }
            return Result(limit.IsCancellationRequested ? ScriptRunOutcome.TimedOut : ScriptRunOutcome.Failed);
        }

        private ScriptRunResult Result(ScriptRunOutcome outcome) => new(outcome, output.ToString(), truncated);

        // Returns null when the channel ended without a protocol outcome.
        private async Task<ScriptRunResult?> ConverseAsync(CancellationTokenSource limit, CancellationToken token)
        {
            try
            {
                await SendAsync(Convert.ToBase64String(Encoding.UTF8.GetBytes(Bootstrap.Value)), token).ConfigureAwait(false);
                if (process.IsContained)
                { await handler.BeginFileAccessAsync(token, waiting => { if (waiting) { Pause(limit); } else { Resume(limit); } }).ConfigureAwait(false); }
                await SendAsync(JsonSerializer.Serialize(new { type = "script", text = script.Text, @base = owner.workingDirectory, nonce, files = process.IsContained }), token)
                    .ConfigureAwait(false);
                var reviewed = false;
                while (await ReadLineAsync(token).ConfigureAwait(false) is { } line)
                {
                    using var message = JsonDocument.Parse(line);
                    var root = message.RootElement;
                    if (profile is not null && owner.containedProfile() != profile)
                    { throw new InvalidOperationException("Contained script admission retired during execution."); }
                    if (!string.Equals(Text(root, "nonce"), nonce, StringComparison.Ordinal))
                    { throw new InvalidDataException("The script host sent an unbound message."); }
                    switch (Text(root, "type"))
                    {
                        case "review" when !reviewed:
                            reviewed = true;
                            var review = ReadReview(root);
                            if (!review.Problems.IsEmpty)
                            {
                                await SendAsync(JsonSerializer.Serialize(new { type = "stop", nonce }), token).ConfigureAwait(false);
                                return new(ScriptRunOutcome.Invalid, problems: review.Problems);
                            }
                            if (!await handler.ReviewAsync(review, token).ConfigureAwait(false))
                            {
                                await SendAsync(JsonSerializer.Serialize(new { type = "stop", nonce }), token).ConfigureAwait(false);
                                return Result(ScriptRunOutcome.Declined);
                            }
                            await SendAsync(JsonSerializer.Serialize(new { type = "start", nonce }), token).ConfigureAwait(false);
                            Resume(limit);
                            break;
                        case "access" when reviewed:
                            var id = Id(root);
                            var decision = ScriptAccessDecision.Denied;
                            if (ReadAccess(root) is { } access)
                            {
                                Pause(limit);
                                decision = await handler.RequestAccessAsync(access, token).ConfigureAwait(false);
                                if (decision == ScriptAccessDecision.CancelRun) { return Result(ScriptRunOutcome.Cancelled); }
                                Resume(limit);
                            }
                            await ReplyAsync(id, decision == ScriptAccessDecision.Allowed, token).ConfigureAwait(false);
                            break;
                        case "program" when reviewed:
                            var programId = Id(root);
                            var program = ReadProgram(root);
                            var allowed = false;
                            if (!process.IsContained && program is { } requested)
                            {
                                Pause(limit);
                                var answer = await handler.RequestAccessAsync(requested.Access, token).ConfigureAwait(false);
                                if (answer == ScriptAccessDecision.CancelRun) { return Result(ScriptRunOutcome.Cancelled); }
                                Resume(limit);
                                allowed = answer == ScriptAccessDecision.Allowed;
                            }
                            if (!allowed)
                            {
                                await SendAsync(JsonSerializer.Serialize(new { type = "program-result", id = programId, allow = false, nonce }), token)
                                    .ConfigureAwait(false);
                                break;
                            }
                            var ran = await RunProgramAsync(program!.Value.Access.Resource.Target, program.Value.Arguments, token)
                                .ConfigureAwait(false);
                            await SendAsync(JsonSerializer.Serialize(new
                            {
                                type = "program-result", id = programId, allow = true, nonce,
                                exitCode = ran.ExitCode, output = ran.Output, error = ran.Error,
                            }), token).ConfigureAwait(false);
                            break;
                        case "file" when reviewed:
                            var fileId = Id(root);
                            var request = JsonSerializer.Deserialize<ScriptFileRequest>(root.GetProperty("request"))
                                ?? throw new InvalidDataException("The file request is missing.");
                            request.Validate();
                            var fileResult = process.IsContained
                                ? await handler.RequestFileAsync(request, token).ConfigureAwait(false) : ScriptFileResult.Unavailable;
                            if (profile is not null && owner.containedProfile() != profile)
                            { throw new InvalidOperationException("Contained script admission retired before disclosure."); }
                            var reply = JsonSerializer.Serialize(new { type = "file-result", id = fileId, nonce, result = fileResult });
                            if (reply.Length > MaximumLineCharacters) { throw new InvalidDataException("The file reply exceeds the bridge limit."); }
                            await SendAsync(reply, token).ConfigureAwait(false);
                            break;
                        case "output" when reviewed:
                            Append(Text(root, "text"));
                            break;
                        case "error" when reviewed:
                            Append("Error: " + Text(root, "text"));
                            break;
                        case "truncated" when reviewed:
                            truncated = true;
                            break;
                        case "done" when reviewed:
                            return Result(root.GetProperty("ok").GetBoolean() ? ScriptRunOutcome.Completed : ScriptRunOutcome.CompletedWithErrors);
                        default:
                            throw new InvalidDataException("The script host sent an unexpected message.");
                    }
                }
                return null;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return null;
            }
            catch (IOException) when (token.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException or KeyNotFoundException
                or InvalidOperationException or FormatException or IOException)
            {
                ProtocolFailed(owner.logger, exception.GetType().Name);
                return Result(ScriptRunOutcome.Failed);
            }
        }

        private void Pause(CancellationTokenSource limit)
        {
            if (clockStarted is not { } started) { return; }
            remaining -= owner.time.GetElapsedTime(started);
            clockStarted = null;
            limit.CancelAfter(Timeout.InfiniteTimeSpan);
            if (remaining <= TimeSpan.Zero) { limit.Cancel(); }
        }

        private void Resume(CancellationTokenSource limit)
        {
            clockStarted = owner.time.GetTimestamp();
            limit.CancelAfter(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero);
        }

        private void Append(string text)
        {
            if (truncated) { return; }
            var separator = output.Length == 0 ? 0 : 1;
            var room = ScriptRunResult.MaximumOutputLength - output.Length - separator;
            if (room <= 0) { truncated = true; return; }
            if (separator == 1) { output.Append('\n'); }
            output.Append(text.Length > room ? text[..room] : text);
            truncated = text.Length > room;
        }

        private long Id(JsonElement root)
        {
            var id = root.GetProperty("id").GetInt64();
            if (id != next++) { throw new InvalidDataException("The script host sent an out-of-order request."); }
            return id;
        }

        private static string Text(JsonElement root, string name) =>
            root.GetProperty(name).GetString() ?? throw new InvalidDataException("A script host message is missing text.");

        private async Task<ScriptProgramResult> RunProgramAsync(string path, IReadOnlyList<string> arguments, CancellationToken token)
        {
            try { return await process.RunProgramAsync(path, arguments, owner.workingDirectory, token).ConfigureAwait(false); }
            catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
            { return new(-1, string.Empty, "The program couldn't start: " + exception.Message); }
        }

        private static (ScriptAccessRequest Access, string[] Arguments)? ReadProgram(JsonElement root)
        {
            var arguments = root.GetProperty("arguments").EnumerateArray()
                .Select(item => item.GetString() ?? throw new InvalidDataException("A program argument is missing.")).ToArray();
            if (arguments.Length > 256 || arguments.Sum(argument => argument.Length + 3) > 32_000) { return null; }
            try { return (new(ScriptResource.Create(ScriptResourceKind.Program, Text(root, "target")), ScriptOperation.Run), arguments); }
            catch (InvalidDataException) { return null; }
        }

        private static ScriptAccessRequest? ReadAccess(JsonElement root)
        {
            ScriptResourceKind? kind = Text(root, "kind") switch
            {
                "program" => ScriptResourceKind.Program,
                "web" => ScriptResourceKind.WebAddress,
                _ => null,
            };
            ScriptOperation? operation = Text(root, "operation") switch
            {
                "run" => ScriptOperation.Run,
                "fetch" => ScriptOperation.Contact,
                _ => null,
            };
            if (kind is null || operation is null) { return null; }
            try { return new(ScriptResource.Create(kind.Value, Text(root, "target")), operation.Value); }
            catch (InvalidDataException) { return null; }
        }

        private static ScriptStaticReview ReadReview(JsonElement root)
        {
            var resources = root.GetProperty("resources").EnumerateArray().Select(ReadAccess).OfType<ScriptAccessRequest>()
                .Take(ScriptStaticReview.MaximumResources).ToArray();
            var problems = root.GetProperty("problems").EnumerateArray().Take(20)
                .Select(item => new ScriptProblem(item.GetProperty("line").GetInt32(), Text(item, "message"))).ToArray();
            return new(resources, problems);
        }

        private Task ReplyAsync(long id, bool allow, CancellationToken token) =>
            SendAsync(JsonSerializer.Serialize(new { type = "decision", id, allow, nonce }), token);

        private async Task SendAsync(string line, CancellationToken token)
        {
            await process.Input.WriteLineAsync(line.AsMemory(), token).ConfigureAwait(false);
            await process.Input.FlushAsync(token).ConfigureAwait(false);
        }

        private async Task<string?> ReadLineAsync(CancellationToken token)
        {
            pending.Clear();
            while (true)
            {
                for (var index = bufferStart; index < bufferEnd; index++)
                {
                    if (buffer[index] != '\n') { continue; }
                    pending.Append(buffer, bufferStart, index - bufferStart);
                    if (pending.Length > MaximumLineCharacters) { throw new InvalidDataException("A script host message was too long."); }
                    bufferStart = index + 1;
                    return pending.ToString().TrimEnd('\r');
                }
                pending.Append(buffer, bufferStart, bufferEnd - bufferStart);
                if (pending.Length > MaximumLineCharacters) { throw new InvalidDataException("A script host message was too long."); }
                bufferStart = 0;
                bufferEnd = await process.Output.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false);
                if (bufferEnd == 0)
                {
                    return pending.Length == 0 ? null : throw new InvalidDataException("The script host ended mid-message.");
                }
            }
        }

        // Standard error is read only so the process never blocks on it; its content is discarded unlogged.
        private async Task DrainErrorsAsync()
        {
            var discard = new char[1024];
            var total = 0;
            try
            {
                int read;
                while ((read = await process.Error.ReadAsync(discard.AsMemory()).ConfigureAwait(false)) != 0)
                {
                    total += read;
                    if (total > MaximumErrorCharacters) { Stop(); }
                }
            }
            catch (IOException) { }
        }

        private void Stop()
        {
            try { process.Stop(); }
            catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
            { StopFailed(owner.logger, exception); }
        }
    }
}
