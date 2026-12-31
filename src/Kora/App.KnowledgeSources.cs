using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.KnowledgeSources;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.KnowledgeSources;
using Kora.KnowledgeSources;
using Kora.Windows.Context;
using Kora.Windows.KnowledgeSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kora;

public sealed partial class App
{
    private KnowledgeSourceAutoRefresh? knowledgeSourceRefresh;
    internal static Task KnowledgeSourceQuiescence { get; private set; } = Task.CompletedTask;
    internal static KnowledgeSourceRefreshIssue KnowledgeSourceIssue(Guid id) =>
        (Current as App)?.knowledgeSourceRefresh?.IssueFor(id) ?? KnowledgeSourceRefreshIssue.None;

    internal static KnowledgeSourceManager NewKnowledgeSourceManager() =>
        new(Services.GetRequiredService<IKnowledgeSourceInspector>(),
            Services.GetRequiredService<WindowsKnowledgeSourceStore>(),
            Services.GetRequiredService<ISecurityAuditLog>(), Services.GetRequiredService<TimeProvider>(),
            Services.GetRequiredService<IKnowledgeSourceCaptureLimitsPreferences>())
        { Ownership = Services.GetRequiredService<KnowledgeSourceOperations>() };

    private void StartKnowledgeSourceRefresh(MainViewModel main)
    {
        Func<bool>? Capture()
        {
            var ownership = OwnershipBridge.AdmissionRevision;
            var privateHost = main.CaptureKnowledgeSourceRefreshAdmission();
            bool Current() => privateHost?.Invoke() == true && OwnershipBridge.IsCapabilityAdmissionOpen
                && !OwnershipBridge.IsHandoffRecoveryRequired && OwnershipBridge.AdmissionRevision == ownership;
            return Current() ? Current : null;
        }
        knowledgeSourceRefresh = new(Services.GetRequiredService<WindowsLocalFileInspector>(), NewKnowledgeSourceManager(),
            Services.GetRequiredService<WindowsKnowledgeSourceStore>(), Services.GetRequiredService<TimeProvider>(),
            Services.GetRequiredService<ILogger<KnowledgeSourceAutoRefresh>>(), Capture);
        main.PropertyChanged += OnKnowledgeSourceHostChanged;
    }

    private void OnKnowledgeSourceHostChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MainViewModel.CanRevealPrivatePresentation) or nameof(MainViewModel.IsProtectedCall)
            or nameof(MainViewModel.CallObservation) or nameof(MainViewModel.IsPrivacyPresentationHeld))
        { knowledgeSourceRefresh?.Recheck(); }
    }

    private void StopKnowledgeSourceRefresh()
    {
        if (viewModel is not null) { viewModel.PropertyChanged -= OnKnowledgeSourceHostChanged; }
        if (knowledgeSourceRefresh is not { } current) { return; }
        knowledgeSourceRefresh = null;
        KnowledgeSourceQuiescence = current.DisposeAsync().AsTask();
    }

    private SessionKnowledgeSourceController CreateSessionKnowledgeSources(MainViewModel main) =>
        new(main, GetPresenceOwner, () =>
        {
            var manager = NewKnowledgeSourceManager();
            return new(Services.GetRequiredService<SessionWorkspaceService>(), manager, Services.GetRequiredService<WindowsKnowledgeSourceStore>(),
                ActivatorUtilities.CreateInstance<KnowledgeSourceAnswerWorkflow>(Services, manager), TimeProvider.System);
        });
}
