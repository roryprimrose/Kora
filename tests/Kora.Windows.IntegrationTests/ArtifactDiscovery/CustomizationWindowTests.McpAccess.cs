using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Artifacts;
using Kora.Core.Customizations;
using Kora.Core.Dependencies;
using Kora.Core.Mcp;
using Kora.Definitions.Artifacts;
using Kora.NativeUxFixture;
using Kora.Windows.Artifacts;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

public sealed partial class CustomizationWindowTests
{
    [Theory]
    [InlineData("")]
    [InlineData("registered-public-client")]
    public Task McpAccessReviewsGateNativeCheckAndSignInAndAllowLocalSignOutWhenDisabled(string clientId) =>
        HeadlessSession.RunAsync(async () =>
        {
            const string address = "https://server.example/mcp/exact";
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            var profile = Path.Combine(fixture.LocalRoot, "access-profile");
            var folder = Directory.CreateDirectory(Path.Combine(fixture.RoamingRoot, "Mcp"));
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, "mcp.json"), """
                {
                  "servers": {
                    "Secure": { "url": "https://server.example/mcp/exact" },
                    "Plain": { "url": "http://legacy.example/mcp" }
                  }
                }
                """, fixture.Token);
            var store = new WindowsCustomizationStore(fixture, profile, Path.Combine(fixture.LocalRoot, "access-user"));
            var use = new ArtifactUsePreferences(fixture);
            using var bundled = EmbeddedArtifactCatalogue.Load();
            using var catalogue = new ArtifactCatalogue(bundled.Artifacts, use);
            var preferences = new LocalArtifactDirectoryPreferences(fixture);
            var settings = new ArtifactDirectoryConfigurationService(preferences, fixture.Audit);
            using var configuration = new McpServerConfigurationService(fixture, preferences, profile, use);
            foreach (var server in configuration.Load()) { settings.SetMcpServerIncluded(server.Id, true); }
            var secure = configuration.Load().Single(server => server.Name is "Secure");
            using var reload = new ArtifactCatalogueReloadService(catalogue, fixture, preferences, settings, configuration,
                NullLogger<ArtifactCatalogueReloadService>.Instance, profileRoamingRoot: profile, use: use);
            await using var admission = new InstructionControlAdmission(fixture.Interactions, fixture.Interactions, new(fixture.Tasks));
            var management = new CustomizationManagementService(store, admission, use, catalogue, fixture.Audit, settings);
            var authoring = new Authoring();
            var broker = new AccessOnlyMcpBroker(secure.Id);
            await using var conversation = new SessionConversationService(fixture.Interactions, fixture.Interactions,
                fixture.Sessions, fixture.Access, new NoAccessModel(), fixture.Time,
                NullLogger<SessionConversationService>.Instance, cancellationAudit: fixture.Audit,
                mcpConfiguration: configuration, mcpBroker: broker);
            using var controller = new CustomizationWindowController(fixture.Main, management, authoring, catalogue, reload,
                static () => true, static () => 1, NullLogger<CustomizationWindowController>.Instance,
                mcpConfiguration: configuration, mcpSettings: settings, mcpConversation: conversation);
            CustomizationWindow? editor = null;
            var next = new TaskCompletionSource<McpAccessReviewWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var observer = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (window is CustomizationWindow customization) { editor = customization; }
                if (window is McpAccessReviewWindow review) { next.TrySetResult(review); }
            });
            async Task Join()
            {
                await controller.WaitForOperation().WaitAsync(TimeSpan.FromSeconds(20), fixture.Token);
                Dispatcher.UIThread.RunJobs();
                editor!.UpdateLayout();
            }
            Task<McpAccessReviewWindow> Review() => next.Task.WaitAsync(TimeSpan.FromSeconds(20), fixture.Token);
            controller.Bind();
            controller.Open();
            await Join();
            var native = editor!;
            native.Kind = CustomizationKind.McpServer;
            Dispatcher.UIThread.RunJobs();
            native.GetVisualDescendants().OfType<Button>().Where(button => Equals(button.Content, "Check access"))
                .Select(button => AutomationProperties.GetName(button)).Should().ContainSingle()
                .Which.Should().Contain("Secure");
            native.GetVisualDescendants().OfType<TextBlock>().Should().NotContain(block => block.Text == address);

            Choose(native, "Check access");
            var cancelled = await Review();
            cancelled.GetVisualDescendants().OfType<TextBlock>().Should().Contain(block => block.Text == address);
            broker.Actions.Should().BeEmpty();
            cancelled.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            await Join();
            broker.Actions.Should().BeEmpty();
            cancelled.Content.Should().BeNull();

            next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Choose(native, "Check access");
            var check = await Review();
            Choose(check, "Check this address");
            await Join();
            broker.Actions.Should().Equal(McpAccessAction.Check);

            next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Choose(native, "Sign in");
            var signIn = await Review();
            signIn.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text)
                .Should().Contain(address).And.Contain(AccessOnlyMcpBroker.Issuer.AbsoluteUri).And.Contain("example.read");
            signIn.GetVisualDescendants().OfType<TextBox>().Single().Text = clientId;
            broker.Actions.Should().Equal(McpAccessAction.Check);
            var continueButton = signIn.GetVisualDescendants().OfType<Button>()
                .Single(button => Equals(button.Content, "Continue to browser sign-in"));
            signIn.Activate();
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Input);
            continueButton.Focus().Should().BeTrue();
            signIn.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await Join();
            signIn.Content.Should().BeNull();
            broker.Actions.Should().Equal(McpAccessAction.Check, McpAccessAction.SignIn);
            broker.ClientId.Should().Be(clientId);

            settings.SetMcpServerIncluded(secure.Id, false);
            broker.MakeSignInUnreadable();
            Dispatcher.UIThread.RunJobs();
            Choose(native, "Refresh");
            await Join();
            Choose(native, "Sign out");
            await Join();
            broker.Actions.Should().Equal(McpAccessAction.Check, McpAccessAction.SignIn, McpAccessAction.SignOut);
            native.Status.Text.Should().Contain("does not sign you out in the browser");
            native.GetVisualDescendants().OfType<Button>().Should().NotContain(button =>
                Equals(button.Content, "Check access") || Equals(button.Content, "Sign in") || Equals(button.Content, "Sign out"));
            authoring.Calls.Should().Be(0);
        });

    private sealed class AccessOnlyMcpBroker(string serverId) : IMcpConnectionBroker, IMcpAccessBroker
    {
        internal static readonly Uri Issuer = new("https://identity.example/tenant");
        private McpAccessStatus status;
        public IMcpAccessBroker Access => this;
        internal List<McpAccessAction> Actions { get; } = [];
        internal string? ClientId { get; private set; }
        internal void MakeSignInUnreadable() => status = McpAccessStatus.Unavailable;

        public McpAccessStatus ReadStatus(string id, long sourceRevision) =>
            string.Equals(id, serverId, StringComparison.Ordinal) ? status : McpAccessStatus.Unknown;

        public async Task<McpAccessStatus> AuthorizeAsync(string id, long sourceRevision, McpEndpoint endpoint,
            McpAccessAction action, McpAccessPresenter present, Func<CancellationToken, Task> validate, CancellationToken token)
        {
            id.Should().Be(serverId);
            if (action == McpAccessAction.SignIn)
            {
                ClientId = await present(new(endpoint, Issuer, "example.read"), token).ConfigureAwait(false);
                if (ClientId is null) { throw new OperationCanceledException(token); }
            }
            await validate(token).ConfigureAwait(false);
            Actions.Add(action);
            status = action == McpAccessAction.Check ? McpAccessStatus.SignInRequired : McpAccessStatus.SignedIn;
            return status;
        }

        public Task<McpAccessStatus> SignOutAsync(string id, CancellationToken token)
        {
            id.Should().Be(serverId);
            Actions.Add(McpAccessAction.SignOut);
            status = McpAccessStatus.Unknown;
            return Task.FromResult(status);
        }

        public Task<IReadOnlyList<McpAccountChoice>> ReadAccountsAsync(CancellationToken token) =>
            throw new InvalidOperationException("Access management does not enumerate accounts.");
        public Task<IMcpConnection> ConnectAsync(McpAccountReference account, CancellationToken token) =>
            throw new InvalidOperationException("Access management does not open a tool connection.");
        public Task RefreshAsync(McpAccountReference account, Func<CancellationToken, Task> validate, CancellationToken token) =>
            throw new InvalidOperationException("Access management does not refresh on display.");
    }

    private sealed class NoAccessModel : IModelTurnAdmission
    {
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context,
            ModelHandoffReview? review, CancellationToken token) =>
            throw new InvalidOperationException("MCP access management is native only.");
    }
}
