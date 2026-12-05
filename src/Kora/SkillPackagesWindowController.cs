using System.Diagnostics;
using System.ComponentModel;
using Avalonia.Controls;

using Kora.Definitions.Skills;
using Kora.Application.ViewModels;
using Kora.Application.Skills;
using Kora.Core.Skills;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class SkillPackagesWindowController : IDisposable, ISkillReviewNavigation
{
    private static readonly ActivitySource ActivitySource =
        new("Kora.Desktop", typeof(SkillPackagesWindowController).Assembly.GetName().Version!.ToString());
    private readonly MainViewModel viewModel;
    private readonly Func<bool> isCurrentHost;
    private readonly ILogger<SkillPackagesWindowController> logger;
    private readonly NativeDetailRenderer renderer;
    private readonly SharedSkillSourcesWindowController sharedSources;
    private readonly Func<SkillPackageCatalogue> loadCatalogue;
    private SkillPackagesView? window;
    private SkillPackagesWindow? adapter;
    private Func<Window>? getWorkbench;
    private Action<SkillPackagesView>? presentWorkbench;
    internal SkillPackagesView? View => window;
    internal void BindWorkbench(Func<Window> owner, Action<SkillPackagesView> present,
        Action<SharedSkillSourcesView>? shared = null)
    {
        getWorkbench = owner;
        presentWorkbench = present;
        if (shared is not null) { sharedSources.BindWorkbench(owner, shared); }
    }
    internal SharedSkillSourcesView? SharedView => sharedSources.View;
    internal Kora.Application.Presentation.IPickerOpenerTarget.PickerOpenerTarget? CaptureRegisterPicker() =>
        disposed ? null : sharedSources.CaptureRegisterPicker();
    private bool disposed;
    private bool opening;
    private bool closeAfterOpening;
    private Action<SkillPackageSnapshot>? executeBundled;
    private Action<SkillPackageSnapshot>? executeBoundBundled;
    private bool controlSessionAvailable;
    private SkillPackageSnapshot? reviewedPackage;
    private BundledRuntimeSetupWindow? runtimeWindow;
    private Kora.Windows.Skills.RuntimeSetup.WindowsBundledRuntimeSetup? runtimeSetup;
    private Func<long>? ownershipRevision;
    internal string RuntimeDescription => runtimeSetup?.Description ?? "The contained runtime setup owner is unavailable.";

    internal void BindRuntimeSetup(Kora.Windows.Skills.RuntimeSetup.WindowsBundledRuntimeSetup setup, Func<long> revision)
    { runtimeSetup = setup; ownershipRevision = revision; }

    private void OpenRuntimeSetup(SkillPackageSnapshot package)
    {
        if (runtimeSetup is null || ownershipRevision is null || window is null) { return; }
        if (runtimeWindow is not null) { runtimeWindow.Activate(); return; }
        var revision = ownershipRevision();
        var opened = new BundledRuntimeSetupWindow(viewModel, runtimeSetup,
            () => !disposed && isCurrentHost() && ownershipRevision() == revision && IsReviewing(package));
        runtimeWindow = opened;
        opened.Closed += (_, _) => runtimeWindow = null;
        opened.Show(window.Owner);
    }

    internal void BindBundledExecution(Action<SkillPackageSnapshot>? execute, Action<SkillPackageSnapshot>? executeBound = null)
    { executeBundled = execute; executeBoundBundled = executeBound; }

    internal void SetControlSessionAvailable(bool available)
    { controlSessionAvailable = available; window?.SetControlSessionAvailable(available); }

    internal bool OpenPackage(string id, Func<bool> eligible) =>
        TryOpen(SkillReviewSurface.BundledPackages, eligible) && window is not null && window.SelectPackage(id);

    internal bool IsReviewing(SkillPackageSnapshot package) => Volatile.Read(ref reviewedPackage) is { } selected
        && string.Equals(selected.DeclaredResourceDigest, package.DeclaredResourceDigest, StringComparison.Ordinal);

    internal SkillPackagesWindowController(MainViewModel viewModel, Func<bool> isCurrentHost,
        ILogger<SkillPackagesWindowController> logger, NativeDetailRenderer renderer,
        SharedSkillDiscoveryService discovery, ILogger<SharedSkillSourcesWindowController> sharedLogger,
        Func<SkillPackageCatalogue>? loadCatalogue = null)
    {
        this.viewModel = viewModel;
        this.isCurrentHost = isCurrentHost;
        this.logger = logger;
        this.renderer = renderer;
        this.loadCatalogue = loadCatalogue ?? EmbeddedSkillCatalogue.Load;
        sharedSources = new(viewModel, discovery, isCurrentHost, sharedLogger);
        viewModel.PrivacyClosureRequested += OnPrivacyClosureRequested;
        viewModel.PropertyChanged += OnMainChanged;
    }

    public bool TryOpen(SkillReviewSurface surface, Func<bool> eligible) => TryOpen(surface, eligible, null);

    public bool TryOpen(SkillReviewSurface surface, Func<bool> eligible, string? packageId)
    {
        if (disposed || opening || !eligible()) { return false; }
        try
        {
            return surface switch
            {
                SkillReviewSurface.BundledPackages => OpenPackages(eligible),
                SkillReviewSurface.SharedSources => sharedSources.TryOpen(eligible),
                SkillReviewSurface.RuntimeSetup => OpenPackageRuntimeSetup(packageId, eligible),
                _ => false,
            };
        }
        catch (InvalidOperationException)
        {
            InspectionDenied(logger, "native-review-unavailable");
            viewModel.ReportHostInteractionFailure("The requested native skill review is unavailable. No inspector was confirmed opened.");
            return false;
        }
    }

    internal void Open() => TryOpen(SkillReviewSurface.BundledPackages, static () => true);

    private bool OpenPackageRuntimeSetup(string? packageId, Func<bool> eligible)
    {
        var package = reviewedPackage;
        if (packageId is null ? !OpenPackages(eligible) : !OpenPackage(packageId, eligible)) { return false; }
        if (packageId is not null) { package = reviewedPackage; }
        if (!eligible() || package is null || !IsReviewing(package)) { return false; }
        OpenRuntimeSetup(package);
        if (runtimeWindow is { IsCurrent: true } && eligible()) { return true; }
        runtimeWindow?.Close();
        return false;
    }

    private bool OpenPackages(Func<bool> eligible)
    {
        using var activity = ActivitySource.StartActivity("presentation.skill-review");
        activity?.SetStatus(ActivityStatusCode.Error);
        if (disposed || !isCurrentHost() || !viewModel.CanRevealPrivatePresentation || !viewModel.IsSkillReviewCallEligible)
        {
            InspectionDenied(logger, "current-host-presentation-required");
            viewModel.ReportHostInteractionFailure("Skill package review requires current host ownership, permitted local presentation and a known call policy.");
            return false;
        }
        try
        {
            if (window is null)
            {
                var catalogue = loadCatalogue();
                if (!eligible() || disposed || !isCurrentHost() || !viewModel.CanRevealPrivatePresentation
                    || !viewModel.IsSkillReviewCallEligible)
                { return false; }
                var revision = viewModel.CallPolicyRevision;
                bool Current() => !disposed && isCurrentHost() && viewModel.CanRevealPrivatePresentation && viewModel.CallPolicyRevision == revision;
                if (getWorkbench is not null && presentWorkbench is not null)
                {
                    window = new(getWorkbench(), catalogue, renderer, sharedSources.Open, Current,
                        package => executeBundled?.Invoke(package), package => executeBoundBundled?.Invoke(package),
                        runtimeSetup is null ? null : OpenRuntimeSetup);
                }
                else
                {
                    adapter = new(catalogue, renderer, sharedSources.Open, Current,
                        package => executeBundled?.Invoke(package), package => executeBoundBundled?.Invoke(package),
                        runtimeSetup is null ? null : OpenRuntimeSetup);
                    window = adapter.View;
                }
                window.CloseRequested += (_, _) => Close();
                window.SetControlSessionAvailable(controlSessionAvailable);
                window.Closed += OnClosed;
                window.PackageChanged += package =>
                {
                    runtimeWindow?.Close();
                    Volatile.Write(ref reviewedPackage, package);
                };
                Volatile.Write(ref reviewedPackage, window.SelectedPackage);
                InspectionAdmitted(logger, catalogue.Packages.Count, false);
            }
            var opened = window;
            if (!opened.IsNativePresented)
            {
                opening = true;
                try
                {
                    if (presentWorkbench is not null) { presentWorkbench(opened); }
                    else { adapter!.Show(); }
                }
                catch (InvalidOperationException) { Close(); throw; }
                finally
                {
                    opening = false;
                    if (closeAfterOpening) { closeAfterOpening = false; Close(); }
                }
            }
            if (!ReferenceEquals(window, opened) || disposed || !eligible()
                || !isCurrentHost() || !viewModel.CanRevealPrivatePresentation || !viewModel.IsSkillReviewCallEligible)
            {
                opened.Close();
                return false;
            }
            opened.Activate();
            activity?.SetStatus(ActivityStatusCode.Ok);
            return true;
        }
        catch (InvalidDataException exception)
        {
            InspectionFailed(logger, exception, "invalid-embedded-catalogue");
            viewModel.ReportHostInteractionFailure("Embedded skill resources failed exact verification. No package is admitted. Repair the application through its verified distribution channel.");
            return false;
        }
    }

    public void Dispose()
    {
        disposed = true;
        viewModel.PrivacyClosureRequested -= OnPrivacyClosureRequested;
        viewModel.PropertyChanged -= OnMainChanged;
        sharedSources.Dispose();
        Close();
    }

    private void OnPrivacyClosureRequested(object? sender, EventArgs eventArgs) => Close();

    private void OnMainChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (string.Equals(args.PropertyName, nameof(MainViewModel.CallPolicyRevision), StringComparison.Ordinal)) { Close(); }
    }

    private void OnClosed(object? sender, EventArgs eventArgs)
    {
        Volatile.Write(ref reviewedPackage, null);
        window = null;
        adapter = null;
    }

    private void Close()
    {
        runtimeWindow?.Close();
        Volatile.Write(ref reviewedPackage, null);
        // WindowOpened is raised before native Show initialization has finished.
        if (opening)
        {
            closeAfterOpening = true;
            window?.ClearPrivateContent();
            return;
        }
        if (window is not null)
        {
            window.Closed -= OnClosed;
            window.Close();
            window = null;
            adapter?.Close();
            adapter = null;
        }
    }
}