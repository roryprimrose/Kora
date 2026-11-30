using System.Buffers.Binary;
using Kora.Core.Configuration;

namespace Kora.Windows.Startup;

public sealed class WindowsLogonStartupRegistration : ILogonStartupRegistration
{
    private readonly IWindowsLogonStartupNative native;
    public WindowsLogonStartupRegistration() : this(new WindowsLogonStartupNative()) { }
    internal WindowsLogonStartupRegistration(IWindowsLogonStartupNative native) => this.native = native;

    public LogonStartupRegistration Inspect()
    {
        var application = native.InspectInstallation();
        if (application is null) { return new(false, null, string.Empty, "Install Kora to have it start when you sign in to Windows."); }
        var command = native.ReadUserCommand();
        if (native.ReadMachineCommand() is not null)
        { return new(false, null, application.Identity, "Kora is already set to start for everyone on this PC, so it can't be changed here."); }
        if (command is not null && !string.Equals(command, Quote(application.Executable), StringComparison.Ordinal))
        { return new(false, null, application.Identity, "Windows already has a different Kora startup entry, so it can't be changed here."); }
        var approval = native.ReadUserApproval();
        if (approval.Length != 0 && (approval.Length != 12 || BinaryPrimitives.ReadUInt32LittleEndian(approval) != 2))
        { return new(false, null, application.Identity, "Kora is turned off in Windows Startup apps. Turn it on there to use this setting."); }
        return new(true, command is not null, application.Identity, null);
    }

    public void Apply(bool enabled, LogonStartupRegistration reviewed, Func<bool> admitted)
    {
        var current = Inspect();
        if (!reviewed.Available || current != reviewed || !admitted())
        { throw new InvalidOperationException("Startup registration, installation or host admission changed after review."); }
        var application = native.InspectInstallation();
        if (application is null || !string.Equals(application.Identity, reviewed.Identity, StringComparison.Ordinal))
        { throw new InvalidOperationException("The reviewed installed application changed."); }
        native.WriteUserCommand(application, reviewed.Enabled == true ? Quote(application.Executable) : null,
            enabled ? Quote(application.Executable) : null, admitted);
        var readback = Inspect();
        if (!readback.Available || !string.Equals(readback.Identity, reviewed.Identity, StringComparison.Ordinal) || readback.Enabled != enabled)
        { throw new InvalidDataException("Windows startup registration readback is unconfirmed."); }
    }

    private static string Quote(string executable)
    {
        if (!Path.IsPathFullyQualified(executable) || Path.GetPathRoot(executable)?.Length != 3
            || !string.Equals(Path.GetFileName(executable), "Kora.exe", StringComparison.Ordinal)
            || executable.IndexOfAny(['"', '\r', '\n', '\0']) >= 0)
        { throw new InvalidDataException("Installed startup executable identity is invalid."); }
        return "\"" + executable + "\"";
    }
}
