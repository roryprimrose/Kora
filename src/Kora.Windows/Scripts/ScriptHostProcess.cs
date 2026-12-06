using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

using Kora.Windows.Skills;
using Microsoft.Win32.SafeHandles;

namespace Kora.Windows.Scripts;

/// <summary>
/// One pwsh.exe and its joined process tree. A separately admitted profile uses the shared AppContainer
/// owner; otherwise this is an ambient kill-on-close job. Standard streams are the run's private channel.
/// </summary>
internal sealed partial class ScriptHostProcess : IAsyncDisposable
{
    private const string Loader =
        "$b=[Console]::In.ReadLine();& ([scriptblock]::Create([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($b))))";
    private static readonly string[] InheritedVariables =
    [
        "ALLUSERSPROFILE", "APPDATA", "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432", "ComSpec",
        "COMPUTERNAME", "HOMEDRIVE", "HOMEPATH", "LOCALAPPDATA", "NUMBER_OF_PROCESSORS", "OS", "PATH", "PATHEXT",
        "PROCESSOR_ARCHITECTURE", "PROCESSOR_IDENTIFIER", "PROCESSOR_LEVEL", "PROCESSOR_REVISION", "ProgramData",
        "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "PUBLIC", "SystemDrive", "SystemRoot", "TEMP", "TMP",
        "USERDOMAIN", "USERNAME", "USERPROFILE", "windir",
    ];
    private readonly Process? process;
    private readonly SafeFileHandle? job;
    private readonly IContainedPowerShellProcess? contained;
    private StreamWriter? containedInput;
    private StreamReader? containedOutput;
    private StreamReader? containedError;
    private bool disposed;

    private ScriptHostProcess(Process process, SafeFileHandle job)
    {
        this.process = process;
        this.job = job;
    }

    private ScriptHostProcess(IContainedPowerShellProcess contained)
    {
        this.contained = contained;
    }

    internal bool IsContained => contained is not null;
    internal StreamWriter Input => contained is null ? process!.StandardInput
        : containedInput ??= new(contained.Input, new UTF8Encoding(false), 1024, true) { NewLine = "\n" };
    internal StreamReader Output => contained is null ? process!.StandardOutput
        : containedOutput ??= new(contained.Output, new UTF8Encoding(false, true), false, 1024, true);
    internal StreamReader Error => contained is null ? process!.StandardError
        : containedError ??= new(contained.Error, new UTF8Encoding(false, true), false, 1024, true);

    internal static ScriptHostProcess CreateContained(ContainedScriptHostProfile profile,
        Func<ContainedScriptHostProfile, string, IContainedPowerShellProcess> launch) => new(launch(profile, Loader));

    internal Task StartContainedAsync(Func<bool> current, CancellationToken token) => contained!.StartAsync(current, token);

    internal static ScriptHostProcess Start(string executable, string workingDirectory)
    {
        if (!Path.IsPathFullyQualified(executable)) { throw new InvalidOperationException("PowerShell needs a full path."); }
        var created = CreateJobObject(0, null);
        if (created.IsInvalid) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
        try
        {
            var limits = new ExtendedLimits { Basic = new BasicLimits { Flags = KillOnJobClose } };
            if (!SetInformationJobObject(created, ExtendedLimitInformation, in limits, (uint)Marshal.SizeOf<ExtendedLimits>()))
            { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false),
                WorkingDirectory = workingDirectory,
                ArgumentList = { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", Loader },
            };
            ReduceEnvironment(start);
            start.Environment["POWERSHELL_TELEMETRY_OPTOUT"] = "1";
            start.Environment["POWERSHELL_UPDATECHECK"] = "Off";
            start.Environment["PSModulePath"] = string.Empty;
            // The bootstrap does nothing until Kora writes to its input, so joining the job after start is safe.
            var started = Process.Start(start) ?? throw new InvalidOperationException("PowerShell didn't start.");
            if (!AssignProcessToJobObject(created, started.SafeHandle))
            {
                var failure = new Win32Exception(Marshal.GetLastPInvokeError());
                started.Kill(entireProcessTree: true);
                started.WaitForExit();
                started.Dispose();
                throw failure;
            }
            return new(started, created);
        }
        catch
        {
            created.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Starts an allowed program for the script with the user's normal access, in this run's job and without the
    /// script's channel, then waits for it and returns its bounded output.
    /// </summary>
    internal async Task<ScriptProgramResult> RunProgramAsync(string path, IReadOnlyList<string> arguments,
        string workingDirectory, CancellationToken cancellationToken)
    {
        if (IsContained) { throw new InvalidOperationException("Contained scripts cannot launch ambient programs."); }
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = workingDirectory,
        };
        foreach (var argument in arguments) { start.ArgumentList.Add(argument); }
        ReduceEnvironment(start);
        using var program = Process.Start(start) ?? throw new InvalidOperationException("The program didn't start.");
        if (!AssignProcessToJobObject(job!, program.SafeHandle) && !program.HasExited)
        {
            var failure = new Win32Exception(Marshal.GetLastPInvokeError());
            program.Kill(entireProcessTree: true);
            await program.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            throw failure;
        }
        program.StandardInput.Close();
        var output = ReadBoundedAsync(program.StandardOutput);
        var error = ReadBoundedAsync(program.StandardError);
        try { await program.WaitForExitAsync(cancellationToken).ConfigureAwait(false); }
        finally { await Task.WhenAll(output, error).ConfigureAwait(false); }
        return new(program.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader)
    {
        var text = new StringBuilder();
        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) != 0)
        {
            if (text.Length < ScriptProgramResult.MaximumTextLength)
            { text.Append(buffer, 0, Math.Min(read, ScriptProgramResult.MaximumTextLength - text.Length)); }
        }
        return text.ToString();
    }

    private static void ReduceEnvironment(ProcessStartInfo start)
    {
        var inherited = start.Environment.ToArray();
        start.Environment.Clear();
        foreach (var (name, value) in inherited)
        {
            if (value is not null && InheritedVariables.Contains(name, StringComparer.OrdinalIgnoreCase)) { start.Environment[name] = value; }
        }
    }

    /// <summary>Ends the script, every program it started and the channel.</summary>
    internal void Stop()
    {
        if (disposed) { return; }
        if (contained is not null) { contained.Stop(); return; }
        if (job!.IsInvalid) { return; }
        if (!TerminateJobObject(job, 1)) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
    }

    /// <summary>Waits until pwsh.exe and every process in its job have ended; failure is not quiescence.</summary>
    internal async Task<int> JoinAsync()
    {
        if (contained is not null) { return await contained.JoinAsync().ConfigureAwait(false); }
        await process!.WaitForExitAsync().ConfigureAwait(false);
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            if (!QueryInformationJobObject(job!, BasicAccountingInformation, out var accounting, (uint)Marshal.SizeOf<Accounting>(), 0))
            { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
            if (accounting.ActiveProcesses == 0) { return process.ExitCode; }
            if (deadline.Elapsed >= TimeSpan.FromSeconds(10))
            { throw new IOException("Programs the script started could not be confirmed stopped."); }
            if (!TerminateJobObject(job!, 1)) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
            await Task.Delay(TimeSpan.FromMilliseconds(10)).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) { return; }
        try
        {
            Stop();
            await JoinAsync().ConfigureAwait(false);
        }
        finally
        {
            disposed = true;
            containedInput?.Dispose();
            containedOutput?.Dispose();
            containedError?.Dispose();
            if (contained is not null) { await contained.DisposeAsync().ConfigureAwait(false); }
            process?.Dispose();
            job?.Dispose();
        }
    }

    private const int ExtendedLimitInformation = 9;
    private const int BasicAccountingInformation = 1;
    private const uint KillOnJobClose = 0x2000;

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        internal long ProcessTime, JobTime;
        internal uint Flags;
        internal nuint MinimumWorkingSet, MaximumWorkingSet;
        internal uint ActiveProcessLimit;
        internal nuint Affinity;
        internal uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters { internal ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        internal BasicLimits Basic;
        internal IoCounters Io;
        internal nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Accounting
    {
        internal long UserTime, KernelTime, PeriodUserTime, PeriodKernelTime;
        internal uint PageFaults, TotalProcesses, ActiveProcesses, TerminatedProcesses;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateJobObject(nint attributes, string? name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(SafeFileHandle job, int kind, in ExtendedLimits limits, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryInformationJobObject(SafeFileHandle job, int kind, out Accounting accounting, uint size, nint returned);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateJobObject(SafeFileHandle job, uint exitCode);
}
