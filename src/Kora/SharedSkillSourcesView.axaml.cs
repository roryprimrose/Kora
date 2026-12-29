using System.Text.Json;
using System.Collections.ObjectModel;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;

using Kora.Application.Skills;
using Kora.Controls;
using Kora.Core.Skills;

namespace Kora;

internal sealed partial class SharedSkillSourcesView : UserControl, IDisposable
{
    internal Window Owner { get; }
    private readonly NativeViewLifetime lifetime;
    private bool disposed;
    private bool wasPresented;
    internal bool IsNativePresented => lifetime.IsPresented;
    internal event EventHandler? Closed;
    internal event EventHandler? CloseRequested;
    internal event EventHandler? PresentationLost;
    internal Func<bool> CapturePresentation() => lifetime.Capture();
    internal void Activate() => Owner.Activate();
    internal void Close() => Dispose();
    private ReadOnlyCollection<SharedSkillSource> sources = Array.AsReadOnly(Array.Empty<SharedSkillSource>());
    private SharedSkillCatalogue? catalogue;
    private bool closed;
    private IReadOnlyList<SharedSkillSnapshot> results = [];
    private bool updatingResults;
    private readonly Func<bool> current;
    private bool busy;
    private long catalogueGeneration;
    private long sourcesGeneration;
    private SharedSkillSource? selectedSource;
    private SharedSkillSnapshot? selectedPackage;
    internal long CatalogueGeneration => Volatile.Read(ref catalogueGeneration);
    internal long SourcesGeneration => Volatile.Read(ref sourcesGeneration);

    internal SharedSkillSource? SourceAt(int number) => number > 0 && number <= sources.Count ? sources[number - 1] : null;
    internal SharedSkillSnapshot? PackageAt(int number) => number > 0 && number <= results.Count ? results[number - 1] : null;
    internal void SelectSource(int number) => this.FindControl<ComboBox>("SourceSelector")!.SelectedIndex = number - 1;
    internal void SelectPackage(int number) => this.FindControl<ComboBox>("SharedPackageSelector")!.SelectedIndex = number - 1;

    public SharedSkillSourcesView() => throw new InvalidOperationException("Use the admitted local shared source inspection route.");

    internal SharedSkillSourcesView(Window owner, Func<Task> register, Func<Task> refresh, Func<Task> discover, Func<Task> verify,
        Func<Task> unregister, Func<bool>? current = null)
    {
        Owner = owner;
        lifetime = new(this, owner, () => !disposed && current?.Invoke() == true);
        this.current = () => lifetime.IsPresented && current?.Invoke() == true;
        AvaloniaXamlLoader.Load(this);
        owner.Closed += OnOwnerClosed;
        lifetime.PresentationChanged += (_, _) =>
        {
            if (lifetime.IsPresented)
            {
                var first = !wasPresented;
                wasPresented = true;
                if (first && SelectedPackage is not null) { ShowSelectedPackage(); }
            }
            else if (wasPresented)
            {
                PresentationLost?.Invoke(this, EventArgs.Empty);
                ClearPrivateContent();
                Report("Shared inspection presentation ended. Private registrations, catalogue and source text were cleared; choose Refresh.");
            }
        };
        this.FindControl<Button>("CloseInspection")!.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        this.FindControl<TextBox>("SharedSource")!.ContextMenu = null;
        this.FindControl<TextBox>("SharedSource")!.ContextFlyout = null;
        this.FindControl<TextBox>("UninspectedEntries")!.ContextMenu = null;
        this.FindControl<TextBox>("UninspectedEntries")!.ContextFlyout = null;
        this.FindControl<Button>("RegisterSource")!.Click += async (_, _) => { if (!closed) { await register(); } };
        this.FindControl<Button>("RefreshSources")!.Click += async (_, _) => { if (!closed) { await refresh(); } };
        this.FindControl<Button>("DiscoverSource")!.Click += async (_, _) => { if (!closed) { await discover(); } };
        this.FindControl<Button>("VerifyRevision")!.Click += async (_, _) => { if (!closed) { await verify(); } };
        this.FindControl<Button>("UnregisterSource")!.Click += async (_, _) => { if (!closed) { await unregister(); } };
        var filter = this.FindControl<ComboBox>("SharedFilter")!;
        filter.ItemsSource = new[] { "All", "Instruction-compatible", "Instruction-incompatible" };
        filter.SelectedIndex = 0;
        var order = this.FindControl<ComboBox>("SharedOrder")!;
        order.ItemsSource = new[] { "Source order", "Name ascending (ordinal)", "Name descending (ordinal)" };
        order.SelectedIndex = 0;
        this.FindControl<Button>("SearchSharedPackages")!.Click += (_, _) => Search();
        var query = this.FindControl<TextBox>("SharedQuery")!;
        void ClearSearch()
        {
            RetireSearch();
            query.Text = string.Empty;
            filter.SelectedIndex = 0;
            order.SelectedIndex = 0;
            Search();
        }
        this.FindControl<Button>("ClearSharedSearch")!.Click += (_, _) => ClearSearch();
        SearchClear.Attach(query, "Clear shared search and restore All and source order", ClearSearch);
        query.PropertyChanged += (_, change) =>
        { if (change.Property == TextBox.TextProperty) { RetireSearch(); } };
        filter.SelectionChanged += (_, _) => RetireSearch();
        order.SelectionChanged += (_, _) => RetireSearch();
        KeyDown += (_, args) => { if (args.Key == Key.Escape && !args.Handled) { CloseRequested?.Invoke(this, EventArgs.Empty); args.Handled = true; } };
        var sourceSelector = this.FindControl<ComboBox>("SourceSelector")!;
        sourceSelector.SelectionChanged += (_, _) =>
        {
            var index = sourceSelector.SelectedIndex;
            Volatile.Write(ref selectedSource, index >= 0 && index < sources.Count ? sources[index] : null);
            ClearCatalogue();
        };
        this.FindControl<ComboBox>("SharedPackageSelector")!.SelectionChanged += (_, _) =>
        {
            var index = this.FindControl<ComboBox>("SharedPackageSelector")!.SelectedIndex;
            Volatile.Write(ref selectedPackage, index >= 0 && index < results.Count ? results[index] : null);
            Interlocked.Increment(ref catalogueGeneration);
            if (!updatingResults) { ShowSelectedPackage(); }
        };
        Closed += (_, _) => { closed = true; ClearPrivateContent(); IdentityFinder.Dispose(); };
    }

    private void OnOwnerClosed(object? sender, EventArgs args) => Dispose();
    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        if (Owner is ResponseWindow primary) { primary.RemoveHostedView(this); }
        lifetime.Dispose();
        Owner.Closed -= OnOwnerClosed;
        Closed?.Invoke(this, EventArgs.Empty);
        if (Owner is SharedSkillSourcesWindow) { Owner.Close(); }
    }

    internal IReadOnlyList<SharedSkillSource> RegisteredSources => Array.AsReadOnly(sources.ToArray());

    // Store admission rechecks these identities off the native UI thread.
    internal SharedSkillSource? SelectedSource => Volatile.Read(ref selectedSource);
    internal SharedSkillSnapshot? SelectedPackage => Volatile.Read(ref selectedPackage);

    internal void SetSources(IReadOnlyList<SharedSkillSource> value)
    {
        if (closed) { throw new InvalidOperationException("The source inspection window is closed."); }
        sources = Array.AsReadOnly(value.ToArray());
        Interlocked.Increment(ref sourcesGeneration);
        Volatile.Write(ref selectedSource, null);
        var selector = this.FindControl<ComboBox>("SourceSelector")!;
        selector.ItemsSource = sources.Select((source, index) => $"Shared skill source {index + 1} | {JsonSerializer.Serialize(source.ProfileRelativeRoot)} | {source.Id:N}").ToArray();
        selector.SelectedIndex = -1;
        ClearCatalogue();
        Report("Registrations loaded without reading any packages. Select a source and choose Show contents.");
    }

    internal void SetCatalogue(SharedSkillCatalogue value)
    {
        if (closed || SelectedSource != value.Source)
        { throw new InvalidOperationException("The exact selected source inspection is no longer current."); }
        catalogue = value;
        Interlocked.Increment(ref catalogueGeneration);
        this.FindControl<TextBox>("SharedQuery")!.Text = string.Empty;
        this.FindControl<ComboBox>("SharedFilter")!.SelectedIndex = 0;
        this.FindControl<ComboBox>("SharedOrder")!.SelectedIndex = 0;
        SetResults(value.Packages, null);
        var selector = this.FindControl<ComboBox>("SharedPackageSelector")!;
        selector.SelectedIndex = busy || value.Packages.Count == 0 ? -1 : 0;
        this.FindControl<TextBlock>("SharedSearchStatus")!.Text = $"{value.Packages.Count} checked snapshots. All includes unavailable entries. Inspection alone does not permit running a skill.";
        Report($"{value.Packages.Count} pinned local snapshots. No scripts or references read. Live sources can change; recheck before relying on the displayed revision.");
    }

    internal void Report(string message) => this.FindControl<TextBlock>("SharedStatus")!.Text = message;

    internal void SetBusy(bool busy)
    {
        this.busy = busy;
        if (busy) { IdentityFinder.Retire(); }
        foreach (var name in new[] { "RegisterSource", "RefreshSources", "DiscoverSource", "VerifyRevision", "SearchSharedPackages", "ClearSharedSearch" })
        { this.FindControl<Button>(name)!.IsEnabled = !busy; }
        this.FindControl<ComboBox>("SourceSelector")!.IsEnabled = !busy;
        this.FindControl<ComboBox>("SharedPackageSelector")!.IsEnabled = !busy;
        this.FindControl<TextBox>("SharedQuery")!.IsEnabled = !busy;
        this.FindControl<ComboBox>("SharedFilter")!.IsEnabled = !busy;
        this.FindControl<ComboBox>("SharedOrder")!.IsEnabled = !busy;
    }

    internal void SetWithdrawalBusy(bool busy)
    {
        if (busy) { IdentityFinder.Retire(); }
        this.FindControl<Button>("UnregisterSource")!.IsEnabled = !busy;
    }

    internal void ClearCatalogue()
    {
        Interlocked.Increment(ref catalogueGeneration);
        Volatile.Write(ref selectedPackage, null);
        catalogue = null;
        results = [];
        this.FindControl<TextBox>("SharedQuery")!.Text = string.Empty;
        this.FindControl<ComboBox>("SharedFilter")!.SelectedIndex = 0;
        this.FindControl<ComboBox>("SharedOrder")!.SelectedIndex = 0;
        this.FindControl<TextBlock>("SharedSearchStatus")!.Text = string.Empty;
        this.FindControl<ComboBox>("SharedPackageSelector")!.ItemsSource = Array.Empty<string>();
        ClearSelection();
        Report("No current catalogue is available for inspection. Choose a registered source, then choose Show contents to read it.");
    }

    private void ClearSelection()
    {
        IdentityFinder.Retire();
        this.FindControl<TextBlock>("SharedIdentity")!.Text = string.Empty;
        this.FindControl<TextBox>("SharedSource")!.Text = string.Empty;
        this.FindControl<TextBox>("UninspectedEntries")!.Text = string.Empty;
        this.FindControl<Expander>("UninspectedDisclosure")!.IsVisible = false;
    }

    internal void ClearPrivateContent()
    {
        Interlocked.Increment(ref sourcesGeneration);
        Volatile.Write(ref selectedSource, null);
        sources = Array.AsReadOnly(Array.Empty<SharedSkillSource>());
        this.FindControl<ComboBox>("SourceSelector")!.ItemsSource = Array.Empty<string>();
        ClearCatalogue();
        Report(string.Empty);
    }

    private void ShowSelectedPackage()
    {
        ClearSelection();
        if (closed || SelectedPackage is not { } package) { return; }
        this.FindControl<TextBlock>("SharedIdentity")!.Text =
            $"{JsonSerializer.Serialize(package.SourceQualifiedIdentity)}\nSource: "
            + $"{JsonSerializer.Serialize(catalogue!.Source.ProfileRelativeRoot + '\\' + package.RelativeFile)}\n"
            + $"Reader: {SharedSkillSnapshot.ReaderVersion} | version: {package.Version ?? "unavailable"}\n"
            + $"SHA-256 exact original bytes: {package.RevisionDigest} | {package.Bytes.Length} bytes\n"
            + $"Compatibility: {(package.IsInstructionCompatible ? "instruction-only compatible" : string.Join(", ", package.UnavailableReasons))}\n"
            + $"Declared tool references: {string.Join(", ", package.DeclaredTools)}\n{SharedSkillSnapshot.InvocationUnavailableReason}";
        this.FindControl<Expander>("UninspectedDisclosure")!.IsVisible = package.UninspectedFiles.Count > 0;
        this.FindControl<TextBox>("UninspectedEntries")!.Text = string.Join(Environment.NewLine,
            package.UninspectedFiles.Select(file => JsonSerializer.Serialize(file)));
        this.FindControl<TextBox>("SharedSource")!.Text = package.Text is null
            || package.UnavailableReasons.Contains("invalid-control-text")
            ? "No safe text projection. Exact original bytes in hexadecimal:\n" + Convert.ToHexString(package.Bytes)
            : package.Text;
        if (!busy)
        {
            var generation = CatalogueGeneration;
            IdentityFinder.Admit(this.FindControl<TextBlock>("SharedIdentity")!.Text!,
                () => !closed && !busy && current() && CatalogueGeneration == generation
                    && ReferenceEquals(SelectedPackage, package));
        }
    }

    private IdentityMetadataFindPane IdentityFinder => this.FindControl<IdentityMetadataFindPane>("IdentityFind")!;

    internal void BindLiteralFindVoice(Kora.Application.ViewModels.MainViewModel host) =>
        IdentityFinder.BindLiteralFindVoice(host);

    private void Search()
    {
        if (closed) { return; }
        IdentityFinder.Retire();
        if (catalogue is null)
        {
            ClearCatalogue();
            this.FindControl<TextBlock>("SharedSearchStatus")!.Text = "No current catalogue is available for inspection. Choose Show contents for the selected registered source first.";
            return;
        }
        var selected = SelectedPackage;
        try
        {
            var matching = SkillCatalogueSearch.Shared(catalogue,
                this.FindControl<TextBox>("SharedQuery")!.Text ?? string.Empty,
                (SkillInstructionFilter)this.FindControl<ComboBox>("SharedFilter")!.SelectedIndex,
                (SkillCatalogueOrder)this.FindControl<ComboBox>("SharedOrder")!.SelectedIndex);
            SetResults(matching, selected);
            this.FindControl<TextBlock>("SharedSearchStatus")!.Text =
                $"{results.Count} of {catalogue.Packages.Count} checked snapshots from the selected source. Inspection alone does not permit running a skill."
                + (selected is not null && SelectedPackage is null ? " The selected item no longer matches. Its private source panes were cleared; explicitly choose a result." : string.Empty);
        }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException)
        {
            SetResults([], null);
            this.FindControl<TextBlock>("SharedSearchStatus")!.Text = "The catalogue search was rejected. No results or selection were shown. Check the displayed search format and filter choices, then choose Search.";
        }
    }

    private void RetireSearch()
    {
        if (closed) { return; }
        Interlocked.Increment(ref catalogueGeneration);
        SetResults([], null);
        Report("Filters or order edited. No source read or revision recheck performed.");
        this.FindControl<TextBlock>("SharedSearchStatus")!.Text =
            "Filters or order changed. The selection and private source panes were cleared. Choose Search to filter and sort the existing checked snapshots without reading the source.";
    }

    private void SetResults(IReadOnlyList<SharedSkillSnapshot> matching, SharedSkillSnapshot? selected)
    {
        updatingResults = true;
        try
        {
            results = matching;
            var selector = this.FindControl<ComboBox>("SharedPackageSelector")!;
            selector.ItemsSource = results.Select((package, index) =>
                $"Shared skill package {index + 1} | {JsonSerializer.Serialize(package.Name ?? "(declared name unavailable)")} | {package.Version ?? "unknown version"} | "
                + $"{JsonSerializer.Serialize(package.SourceQualifiedIdentity)} | {JsonSerializer.Serialize(package.RelativeFile)} | "
                + (package.IsInstructionCompatible ? "instruction-compatible; invocation unavailable" : "instruction-incompatible; invocation unavailable")).ToArray();
            selector.SelectedIndex = results.ToList().FindIndex(package => ReferenceEquals(package, selected));
            Volatile.Write(ref selectedPackage, selector.SelectedIndex >= 0 ? results[selector.SelectedIndex] : null);
        }
        finally { updatingResults = false; }
        if (SelectedPackage is null) { ClearSelection(); }
    }
}
