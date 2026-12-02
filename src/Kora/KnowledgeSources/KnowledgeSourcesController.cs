using Avalonia.Controls;

using Kora.Application.Configuration;
using Kora.Application.KnowledgeSources;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.KnowledgeSources;
using Kora.Windows.KnowledgeSources;

using Microsoft.Extensions.DependencyInjection;

namespace Kora.KnowledgeSources;

/// <summary>
/// Owns the device-local knowledge source manager in the workbench. It opens from Customizations or from a voice or
/// typed knowledge source command.
/// </summary>
internal sealed class KnowledgeSourcesController : IDisposable
{
    private readonly MainViewModel model;
    private readonly Func<Window> owner;
    private KnowledgeSourcesView? view;
    private bool disposed;

    internal KnowledgeSourcesController(MainViewModel model, Func<Window> owner)
    {
        this.model = model;
        this.owner = owner;
        model.KnowledgeSourceAnswerRequested += OnKnowledgeSourceAnswer;
        model.KnowledgeSourceCaptureLimitsRequested += OnKnowledgeSourceCaptureLimits;
        model.PrivacyClosureRequested += OnPrivacyClosed;
    }

    internal void Open()
    {
        if (disposed || !model.CanRevealPrivatePresentation || model.IsProtectedCall)
        { throw new InvalidOperationException("Private native knowledge source management is unavailable."); }
        Show().Activate();
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        model.KnowledgeSourceAnswerRequested -= OnKnowledgeSourceAnswer;
        model.KnowledgeSourceCaptureLimitsRequested -= OnKnowledgeSourceCaptureLimits;
        model.PrivacyClosureRequested -= OnPrivacyClosed;
        view?.Close();
    }

    private Task OnKnowledgeSourceAnswer(KnowledgeSourceAnswerCommand command, Func<bool> eligible) =>
        Show().OpenAnswerAsync(command, eligible);

    private Task OnKnowledgeSourceCaptureLimits(KnowledgeSourceCaptureLimitsCommand command, Func<bool> eligible) =>
        Show().OpenCaptureLimitsAsync(command, eligible);

    private void OnPrivacyClosed(object? sender, EventArgs args) => view?.Close();

    private KnowledgeSourcesView Show()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (view is not null) { return view; }
        var paths = App.Services.GetRequiredService<IApplicationDataPaths>();
        var audit = App.Services.GetRequiredService<ISecurityAuditLog>();
        var limitsPreferences = new LocalKnowledgeSourceCaptureLimitsPreferences(paths);
        var store = new WindowsKnowledgeSourceStore(paths, limitsPreferences);
        var manager = new KnowledgeSourceManager(App.Services.GetRequiredService<IKnowledgeSourceInspector>(),
            store, audit, TimeProvider.System, limitsPreferences);
        var limits = new KnowledgeSourceCaptureLimitsConfigurationService(store, limitsPreferences, audit, TimeProvider.System,
            App.Services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<KnowledgeSourceCaptureLimitsConfigurationService>>());
        var workflow = ActivatorUtilities.CreateInstance<KnowledgeSourceAnswerWorkflow>(App.Services, manager);
        var created = new KnowledgeSourcesView(owner(), model, manager, answers: workflow, captureLimits: limits);
        view = created;
        created.Closed += (_, _) => { if (ReferenceEquals(view, created)) { view = null; } };
        created.Show();
        return created;
    }
}
