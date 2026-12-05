namespace Kora.Windows.Dependencies;

/// <summary>
/// A GitHub device-flow code to show the user. The private device code that polls for the token never leaves the
/// account owner and is never printed.
/// </summary>
public sealed class CopilotSignInCode
{
    internal CopilotSignInCode(string userCode, Uri verificationUri, DateTimeOffset expiresAt, TimeSpan interval, string deviceCode)
    {
        UserCode = userCode; VerificationUri = verificationUri; ExpiresAt = expiresAt; Interval = interval; DeviceCode = deviceCode;
    }

    public string UserCode { get; }
    public Uri VerificationUri { get; }
    public DateTimeOffset ExpiresAt { get; }
    internal TimeSpan Interval { get; }
    internal string DeviceCode { get; }

    public override string ToString() => nameof(CopilotSignInCode);
}
