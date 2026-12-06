using Kora.Core.Network.ExternalBrowser;
using Kora.Core.Presentation;
using Kora.Application.Presentation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.Network.ExternalBrowser;

public sealed class ExternalBrowserReview
{
    internal ExternalBrowserReview(WebResultSnapshot snapshot, ExternalBrowserDestination destination,
        Func<bool> current, ExternalBrowserNetworkAdmission network, DateTimeOffset expiresAt)
        : this(destination, current, network, expiresAt)
    {
        Snapshot = snapshot;
    }

    internal ExternalBrowserReview(ExternalBrowserDestination destination, Func<bool> current,
        ExternalBrowserNetworkAdmission network, DateTimeOffset expiresAt,
        FinalDocumentNavigationRequest? finalSource = null)
    {
        Destination = destination;
        Current = current;
        Network = network;
        ExpiresAt = expiresAt;
        FinalSource = finalSource;
    }

    public Guid Id { get; } = Guid.NewGuid();
    public ExternalBrowserDestination Destination { get; }
    public RequestOrigin Origin { get; } = HostActivity.RequireCurrent().Request.Origin;
    public bool IsLaunching { get; internal set; }
    public ExternalBrowserLaunchOutcome? Outcome { get; internal set; }
    internal HostRequest? VoiceReadbackAction { get; set; }
    internal bool IsIssueReport { get; set; }
    public string VoiceReadback => (IsIssueReport && Destination.Address.AbsolutePath.EndsWith("/issues/new", StringComparison.Ordinal)
        ? Kora.Application.Diagnostics.GitHubExceptionReport.NewIssueVoiceReadback
        : $"Exact ASCII HTTPS destination: {Destination.ExactAddress}. "
            + $"Host: {Destination.Address.IdnHost}. Opens outside Kora. {Disclosure}")
        + (IsIssueReport
            ? " Say exception report confirm to open once, or exception report cancel."
            : " Say confirm external browser to open this exact destination once, or cancel external browser.");
    public const string Disclosure = "External website. Open this exact HTTPS destination once in the Windows registered browser. "
        + "Your external browser's identity, signed-in accounts, cookies, permissions and networking are user/browser-managed, "
        + "not protected by Kora's embedded sandbox. The website may receive IP, device and browser metadata and URL parameters. "
        + "No conversation, clipboard or page text is sent by Kora. This does not read, scrape or summarise the page. "
        + "Kora cannot stop or close the external browser or its background requests, including on lock, cancellation or privacy closure.";
    internal WebResultSnapshot? Snapshot { get; }
    public FinalDocumentNavigationRequest? FinalSource { get; }
    internal Func<bool> Current { get; }
    internal ExternalBrowserNetworkAdmission Network { get; }
    internal DateTimeOffset ExpiresAt { get; }
}
