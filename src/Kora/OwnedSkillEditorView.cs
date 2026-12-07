using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kora.Application.Skills;
using Kora.Core.Skills;
using System.Text;
using OwnedSkillConfirmation = Kora.Application.Skills.OwnedSkillAuthoringCommand.Confirmation;

namespace Kora;

internal sealed class OwnedSkillEditorView : UserControl, IOwnedSkillSaveReview, IOwnedSkillRenameReview, IOwnedSkillDeletionReview, IDisposable
{
    internal Window Owner { get; }
    private readonly NativeViewLifetime presentation;
    private bool disposed;
    private Action? cancelDecision;
    private Func<bool>? startFixtureReview;
    internal Func<OwnedSkillConfirmation, IDisposable>? BindConfirmation { get; set; }
    internal Func<Task> ConfirmationOperation { get; set; } = static () => Task.CompletedTask;
    internal async Task<bool> StartFixtureReview(Func<bool> admitted) =>
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => admitted() && startFixtureReview?.Invoke() == true);
    internal bool IsNativePresented => presentation.IsPresented;
    internal Func<bool> CapturePresentation() => presentation.Capture();
    internal event EventHandler<WindowClosingEventArgs>? Closing;
    internal event EventHandler? CloseRequested;
    internal event EventHandler? PresentationLost;
    internal event Action? PresentRequested;
    internal void Activate() => Owner.Activate();
    internal void Hide() => IsVisible = false;
    internal void Close() => Dispose();
    internal readonly TextBox IdInput = new() { PlaceholderText = "canonical-skill-id" };
    internal readonly TextBox VersionInput = new() { Text = "1.0.0" };
    internal readonly TextBox NameInput = new();
    internal readonly TextBox DescriptionInput = new();
    internal readonly TextBox Guidance = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 140 };
    internal readonly TextBox Critique = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 100 };
    internal readonly TextBox Fixture = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 100 };
    internal readonly TextBox Purpose = new() { IsReadOnly = true, AcceptsReturn = true, MaxHeight = 80 };
    internal readonly TextBox ExpectedInput = new() { AcceptsReturn = true, MaxHeight = 80 };
    internal readonly TextBox ExpectedOutput = new() { AcceptsReturn = true, MaxHeight = 80 };
    internal readonly ComboBox Saved = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    internal readonly TextBox RenameId = new() { PlaceholderText = "new-canonical-skill-id" };
    internal readonly ComboBox PendingRenames = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    internal readonly ComboBox Tool = new() { ItemsSource = new[] { "No tools (native v1)", "Host WebPageGet only (native v2)", "One exact read-only MCP tool (native v6)" }, SelectedIndex = 0 };
    internal readonly TextBox McpServer = new() { IsUndoEnabled = false };
    internal readonly TextBox McpSourceRevision = new() { IsUndoEnabled = false };
    internal readonly TextBox McpTool = new() { IsUndoEnabled = false };
    internal readonly TextBox McpSchemaDigest = new() { IsUndoEnabled = false };
    internal readonly ComboBox InputFormat = new() { ItemsSource = new[] { "Literal guidance (native v1/v2)", "Required literal guidance inputs (native v3; no tools)" }, SelectedIndex = 0 };
    internal readonly TextBox ComponentPath = new() { PlaceholderText = @"references\notes.md" };
    internal readonly TextBox ComponentBody = new() { AcceptsReturn = true, IsUndoEnabled = false, Height = 100 };
    private readonly ComboBox components = new();
    private readonly Dictionary<string, byte[]> referenceContents = new(StringComparer.Ordinal);
    private bool loadingComponent;
    private bool componentDirty;
    internal OwnedDeclarativeSkillSnapshot? BasePackage { get; set; }
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private Window? review;
    private readonly Func<bool> eligible;
    internal event Action? DraftChanged;
    internal event Action? CritiqueChanged;
    internal event Action? RenameTargetChanged;
    internal event Action? FixtureChanged;

    internal OwnedSkillEditorView(Window owner, Action<string> run, Func<bool> eligible, Func<bool> privateEligible)
    {
        Owner = owner;
        this.eligible = eligible;
        presentation = new(this, owner, () => !disposed && privateEligible());
        presentation.PresentationChanged += (_, _) =>
        {
            if (!presentation.IsPresented)
            {
                RetireReview();
                PresentationLost?.Invoke(this, EventArgs.Empty);
            }
        };
        owner.Closing += OnOwnerClosing;
        owner.Closed += OnOwnerClosed;
        var panel = new DockPanel { Margin = new(12) };
        var fields = new StackPanel { Spacing = 4 };
        foreach (var pair in new[] { ("Skill ID", IdInput), ("New version", VersionInput), ("Readable name", NameInput),
            ("Description", DescriptionInput) })
        {
            fields.Children.Add(new TextBlock { Text = pair.Item1 });
            AutomationProperties.SetName(pair.Item2, pair.Item1);
            fields.Children.Add(pair.Item2);
            pair.Item2.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) { DraftChanged?.Invoke(); } };
        }
        Guidance.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) { DraftChanged?.Invoke(); } };
        Critique.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) { CritiqueChanged?.Invoke(); } };
        Fixture.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) { FixtureChanged?.Invoke(); } };
        Tool.SelectionChanged += (_, _) => DraftChanged?.Invoke();
        AutomationProperties.SetName(Tool, "Exact existing host capability");
        fields.Children.Add(new TextBlock { Text = "Host capability declaration (not permission)" });
        fields.Children.Add(Tool);
        foreach (var pair in new[] { ("Declared MCP server SHA-256", McpServer), ("Declared MCP source revision SHA-256", McpSourceRevision),
            ("Declared exact MCP tool name", McpTool), ("Declared MCP schema SHA-256", McpSchemaDigest) })
        {
            fields.Children.Add(new TextBlock { Text = pair.Item1 });
            AutomationProperties.SetName(pair.Item2, pair.Item1);
            fields.Children.Add(pair.Item2);
            pair.Item2.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) { DraftChanged?.Invoke(); } };
        }
        InputFormat.SelectionChanged += (_, _) => DraftChanged?.Invoke();
        InputFormat.ItemsSource = new[] { "Literal guidance (native v1/v2)", "Required literal guidance inputs (native v3; no tools)",
            "Declared Markdown component package (native v5; literal; no tools)" };
        AutomationProperties.SetName(InputFormat, "Explicit guidance input format");
        fields.Children.Add(InputFormat);
        AutomationProperties.SetName(Guidance, "Literal declarative workflow guidance");
        fields.Children.Add(new TextBlock
        {
            Text = "Local only. Native v5 adds one to four explicitly authored plain Markdown components; no file imports, scripts or tools. Native v1/v2/v3 retain their existing meaning. Saving the whole package remains disabled; it never invokes or proves harmlessness.",
            TextWrapping = TextWrapping.Wrap,
        });
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var action in new[] { "Create", "Refine", "Cancel refinement", "Validate", "Test", "Cancel test", "Save", "List", "Reopen", "Delete", "Use", "Cancel" })
        {
            var button = new Button { Content = action, Margin = new(3) };
            button.Click += (_, _) => run(action.ToLowerInvariant().Replace(' ', '-'));
            buttons.Children.Add(button);
        }
        fields.Children.Add(buttons);
        foreach (var pair in new[] { ("Original new-skill purpose", Purpose), ("Expected input (or explicitly none)", ExpectedInput),
            ("Expected output", ExpectedOutput) })
        {
            fields.Children.Add(new TextBlock { Text = pair.Item1 });
            AutomationProperties.SetName(pair.Item2, pair.Item1);
            fields.Children.Add(pair.Item2);
            pair.Item2.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) { DraftChanged?.Invoke(); } };
        }
        var generate = new Button { Content = "Generate initial guidance", Margin = new(3) };
        generate.Click += (_, _) => run("generate");
        fields.Children.Add(new TextBlock
        {
            Text = "Initial generation: select native v1 or native v3 with no tools. For v3, explicitly declare required names below using ${input:name} markers in first-use order before Generate. Expected input/output prose never declares names. The proposal must preserve exactly those names; saving and use remain separate.",
            TextWrapping = TextWrapping.Wrap,
        });
        fields.Children.Add(generate);
        fields.Children.Add(Saved);
        AutomationProperties.SetName(ComponentPath, "Exact declared package-relative Markdown component path");
        AutomationProperties.SetName(ComponentBody, "Complete literal Markdown component body");
        AutomationProperties.SetName(components, "Declared component tree paths");
        fields.Children.Add(new TextBlock { Text = "Native v5 component tree: manifest.yaml, instructions.md, and exactly these declared Markdown paths" });
        fields.Children.Add(components);
        fields.Children.Add(ComponentPath);
        fields.Children.Add(ComponentBody);
        foreach (var action in new[] { "Apply component", "Remove component" })
        {
            var button = new Button { Content = action };
            button.Click += (_, _) => run(action is "Apply component" ? "apply-component" : "remove-component");
            fields.Children.Add(button);
        }
        components.SelectionChanged += (_, _) =>
        {
            if (components.SelectedItem is not string path) { return; }
            if (componentDirty) { Report("Apply or explicitly remove the current component edit before selecting another component."); return; }
            loadingComponent = true;
            ComponentPath.Text = path;
            ComponentBody.Text = new UTF8Encoding(false, true).GetString(referenceContents[path]);
            loadingComponent = false;
            componentDirty = false;
        };
        foreach (var box in new[] { ComponentPath, ComponentBody })
        {
            box.PropertyChanged += (_, args) =>
            {
                if (!loadingComponent && args.Property == TextBox.TextProperty)
                { componentDirty = true; DraftChanged?.Invoke(); }
            };
        }
        fields.Children.Add(new TextBlock { Text = "Rename selected saved package ID (version and readable name remain unchanged)" });
        AutomationProperties.SetName(RenameId, "New owned package ID");
        fields.Children.Add(RenameId);
        RenameId.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty) { RenameTargetChanged?.Invoke(); RetireReview(); }
        };
        var rename = new Button { Content = "Rename selected package", Margin = new(3) };
        rename.Click += (_, _) => run("rename");
        fields.Children.Add(rename);
        AutomationProperties.SetName(PendingRenames, "Pending exact package renames");
        fields.Children.Add(PendingRenames);
        var recoverRename = new Button { Content = "Recover selected rename", Margin = new(3) };
        recoverRename.Click += (_, _) => run("recover-rename");
        fields.Children.Add(recoverRename);
        var close = new Button { Content = "Close editor", Name = "CloseOwnedSkillEditor", Margin = new(3) };
        close.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        fields.Children.Add(close);
        fields.Children.Add(new TextBlock { Text = "Original critique for explicit local guidance refinement" });
        AutomationProperties.SetName(Critique, "Original skill guidance critique");
        fields.Children.Add(Critique);
        fields.Children.Add(new TextBlock
        {
            Text = "SIMULATED native v1 example only. Its JSON stays in memory: input and 1-8 assertions, with kind equals or contains and a value. No tools or simulated tool responses. Review before explicitly starting on-device inference. Saving and enabling remain separate.",
            TextWrapping = TextWrapping.Wrap,
        });
        AutomationProperties.SetName(Fixture, "Volatile simulated skill fixture JSON");
        fields.Children.Add(Fixture);
        DockPanel.SetDock(fields, Dock.Top);
        var editorFields = new ScrollViewer { Content = fields, MaxHeight = 550 };
        DockPanel.SetDock(editorFields, Dock.Top);
        panel.Children.Add(editorFields);
        DockPanel.SetDock(status, Dock.Bottom);
        panel.Children.Add(status);
        panel.Children.Add(Guidance);
        Guidance.MinHeight = 120;
        Content = new ScrollViewer { Content = panel };
    }

    internal void Report(string message) => status.Text = message;
    internal bool ShowForPrivateRecovery(Func<bool> privateEligible)
    {
        if (!privateEligible()) { return false; }
        if (PresentRequested is { } present) { present(); }
        else { IsVisible = true; Owner.Show(); }
        Activate();
        return IsNativePresented && privateEligible();
    }
    internal void RetireReview()
    {
        review?.Close();
        cancelDecision?.Invoke();
    }
    internal OwnedDeclarativeSkillDocument Document()
    {
        if (componentDirty) { throw new InvalidOperationException("Apply or explicitly remove the edited component before validating the complete tree."); }
        return Build(referenceContents);
    }

    private OwnedDeclarativeSkillDocument Build(Dictionary<string, byte[]> references) =>
        InputFormat.SelectedIndex == 2
        ? Tool.SelectedIndex == 0
            ? OwnedDeclarativeSkillDocument.CreatePackage(IdInput.Text ?? "", VersionInput.Text ?? "",
                NameInput.Text ?? "", DescriptionInput.Text ?? "", Guidance.Text ?? "", references)
            : throw new InvalidDataException("Owned Markdown packages declare tools none.")
        : references.Count != 0 ? throw new InvalidDataException("Select native v5 explicitly or remove every component; old formats cannot silently drop components.")
        : Tool.SelectedIndex == 2
        ? InputFormat.SelectedIndex == 0
            ? BasePackage is { Document.Tool: OwnedSkillToolSelection.ReadOnlyMcp } original
                && string.Equals(IdInput.Text, original.Document.Id, StringComparison.Ordinal)
                && string.Equals(NameInput.Text, original.Document.Name, StringComparison.Ordinal)
                && string.Equals(DescriptionInput.Text, original.Document.Description, StringComparison.Ordinal)
                && string.Equals(McpServer.Text, original.Document.McpReference!.ServerId, StringComparison.Ordinal)
                && string.Equals(McpSourceRevision.Text, original.Document.McpReference.SourceRevision, StringComparison.Ordinal)
                && string.Equals(McpTool.Text, original.Document.McpReference.ToolName, StringComparison.Ordinal)
                && string.Equals(McpSchemaDigest.Text, original.Document.McpReference.SchemaDigest, StringComparison.Ordinal)
                ? OwnedSkillGuidanceRefinementService.CreateReopenedMcpDraft(original, VersionInput.Text ?? "", Guidance.Text ?? "")
                : OwnedDeclarativeSkillDocument.CreateMcp(IdInput.Text ?? "", VersionInput.Text ?? "", NameInput.Text ?? "",
                DescriptionInput.Text ?? "", Guidance.Text ?? "",
                new(McpServer.Text ?? "", McpSourceRevision.Text ?? "", McpTool.Text ?? "", McpSchemaDigest.Text ?? ""))
            : throw new InvalidDataException("Native v6 MCP guidance is literal and reference-free; it cannot declare inputs.")
        : OwnedDeclarativeSkillDocument.Create(
        IdInput.Text ?? "", VersionInput.Text ?? "", NameInput.Text ?? "", DescriptionInput.Text ?? "", Guidance.Text ?? "",
        Tool.SelectedIndex switch
        {
            0 => OwnedSkillToolSelection.None,
            1 => OwnedSkillToolSelection.WebPageGet,
            _ => throw new InvalidOperationException("Select one supported host capability declaration."),
        }, InputFormat.SelectedIndex switch
        {
            0 => OwnedSkillGuidanceFormat.Literal,
            1 => OwnedSkillGuidanceFormat.RequiredLiteralInputs,
            _ => throw new InvalidOperationException("Select one supported guidance input format."),
        });

    internal void ApplyComponent(string path, string body)
    {
        if (InputFormat.SelectedIndex != 2) { throw new InvalidOperationException("Select native v5 explicitly before adding components."); }
        if (componentDirty && (!string.Equals(ComponentPath.Text, path, StringComparison.Ordinal)
            || !string.Equals(ComponentBody.Text, body, StringComparison.Ordinal)))
        { throw new InvalidOperationException("Apply or explicitly remove the current component edit before replacing another component."); }
        var proposed = new Dictionary<string, byte[]>(referenceContents, StringComparer.Ordinal);
        try { proposed[path] = new UTF8Encoding(false, true).GetBytes(body); }
        catch (EncoderFallbackException exception) { throw new InvalidDataException("Component text must be well-formed Unicode.", exception); }
        _ = Build(proposed);
        referenceContents.Clear();
        foreach (var pair in proposed) { referenceContents.Add(pair.Key, pair.Value); }
        RefreshComponents();
    }

    internal void RemoveComponent(string path)
    {
        if (componentDirty && !string.Equals(ComponentPath.Text, path, StringComparison.Ordinal))
        { throw new InvalidOperationException("Apply or explicitly remove the current component edit first."); }
        if (!referenceContents.Remove(path) && !(componentDirty && string.Equals(ComponentPath.Text, path, StringComparison.Ordinal)))
        { throw new InvalidOperationException("Select one exact currently declared component to remove."); }
        RefreshComponents();
    }

    internal void LoadComponents(OwnedDeclarativeSkillSnapshot? snapshot)
    {
        BasePackage = snapshot;
        referenceContents.Clear();
        foreach (var reference in snapshot?.Document.References ?? [])
        { referenceContents.Add(reference.RelativePath, reference.Bytes.ToArray()); }
        RefreshComponents();
    }

    private void RefreshComponents()
    {
        loadingComponent = true;
        components.ItemsSource = referenceContents.Keys.ToArray();
        components.SelectedIndex = -1;
        ComponentPath.Text = "";
        ComponentBody.Text = "";
        loadingComponent = false;
        componentDirty = false;
        DraftChanged?.Invoke();
    }

    private string DescribeTree(OwnedDeclarativeSkillDocument document)
    {
        var before = BasePackage?.Document;
        var old = before is null ? new Dictionary<string, byte[]>(StringComparer.Ordinal)
            : Files(before);
        var current = Files(document);
        var tree = string.Join("\n", old.Keys.Union(current.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(path =>
            !current.TryGetValue(path, out var bytes) ? "REMOVED " + path + " (" + old[path].Length + " bytes)"
                : !old.TryGetValue(path, out var previous) ? "ADDED " + path + " (" + bytes.Length + " bytes)"
                : (previous.AsSpan().SequenceEqual(bytes) ? "UNCHANGED " : "MODIFIED ") + path + " (" + bytes.Length + " bytes)"));
        return "Source: " + (before is null ? "original-user volatile draft" : before.Id + " " + before.Version + " / " + before.RevisionDigest)
            + "\nWhole destination package digest: " + document.RevisionDigest + "\n" + tree
            + "\nComplete proposed package:\n" + document.CompleteText;
    }

    private static Dictionary<string, byte[]> Files(OwnedDeclarativeSkillDocument document)
    {
        var files = document.References.ToDictionary(item => item.RelativePath, item => item.Bytes.ToArray(), StringComparer.Ordinal);
        files.Add("manifest.yaml", document.ManifestBytes.ToArray());
        files.Add("instructions.md", document.InstructionBytes.ToArray());
        return files;
    }

    public async Task<bool> Review(OwnedDeclarativeSkillDocument document, string destination, CancellationToken token) =>
        document.Tool == OwnedSkillToolSelection.ReadOnlyMcp && BasePackage is { } original
        ? await ChooseOnUi("Review complete skill package",
            "Exact new version directory: " + destination
                + "\nDeclared package capability: read-only MCP. Guidance refinement, if used, runs with tools none, not that capability. "
                + "Compare the complete original and new immutable package, including every native-selected change. "
                + "Refinement cannot change the manifest; the new version is selected natively. "
                + "Saving remains disabled, without grants; independent review/enable/invoke still required.",
            Complete(original.Document), Complete(document), ["Continue to separate native publication confirmation", "Cancel"], token,
            firstLabel: "Complete original package", secondLabel: "Complete proposed package",
            confirmation: new("review-publish", document.Id, document.Version), readback: PublicationReadback(document, destination, false)) == 0
        : document.ReferenceDeclaration is null && BasePackage?.Document.ReferenceDeclaration is null
        ? await ChooseOnUi("Review complete skill package",
            "Exact new version directory: " + destination
                + "\nExactly TWO files: manifest.yaml and instructions.md. Local only; references none. Declared capability: " + document.Tool
                + ". Saved inactive/unselected; use requires separate review and enablement. Tool actions still require independent permission.",
            document.ManifestText, document.Guidance, ["Continue to separate native publication confirmation", "Cancel"], token,
            confirmation: new("review-publish", document.Id, document.Version), readback: PublicationReadback(document, destination, false)) == 0
        : await ChooseOnUi("Review complete skill package",
            "Exact new version directory: " + destination
                + "\nExact complete declared tree. Local only. Declared capability: " + document.Tool
                + ". Saved inactive/unselected; use requires separate review and enablement. Tool actions still require independent permission.",
            BasePackage?.Document.CompleteText ?? "(no saved source)", DescribeTree(document),
            ["Continue to separate native publication confirmation", "Cancel"], token,
            firstLabel: "Complete original package", secondLabel: "Exact tree changes and complete proposed bytes",
            confirmation: new("review-publish", document.Id, document.Version), readback: PublicationReadback(document, destination, false)) == 0;

    public async Task<bool> ConfirmPublication(OwnedDeclarativeSkillDocument document, string destination, CancellationToken token) =>
        document.ReferenceDeclaration is null && BasePackage?.Document.ReferenceDeclaration is null
        ? await ChooseOnUi("Confirm exact new skill publication",
            "Publish this exact reviewed TWO-file package at " + destination
                + "? Existing versions will never be replaced. The saved package remains inactive. Use requires a separate exact-version review and enablement.",
            document.ManifestText, document.Guidance, ["Publish exact new version", "Cancel"], token,
            confirmation: new("confirm-publish", document.Id, document.Version), readback: PublicationReadback(document, destination, true)) == 0
        : await ChooseOnUi("Confirm exact new skill publication",
            "Publish this exact reviewed whole package at " + destination
                + "? Existing versions will never be replaced. The saved package remains inactive. Use requires a separate exact-version review and enablement.",
            BasePackage?.Document.CompleteText ?? "(no saved source)", DescribeTree(document), ["Publish exact new version", "Cancel"], token,
            firstLabel: "Complete original package", secondLabel: "Exact tree changes and complete proposed bytes",
            confirmation: new("confirm-publish", document.Id, document.Version), readback: PublicationReadback(document, destination, true)) == 0;

    private static string PublicationReadback(OwnedDeclarativeSkillDocument document, string destination, bool publish) =>
        $"{document.Name}, ID {document.Id}, version {document.Version}. Destination: {destination}. "
        + $"{document.References.Count + 2} files. "
        + (publish ? "Publish this reviewed new version. Existing versions are not replaced. "
            : "Continue to the separate publication confirmation. No files are saved at this stage. ")
        + "The saved skill remains inactive. Nothing is enabled, granted or invoked.";

    internal async Task<bool> ConfirmComponentRead(OwnedDeclarativeSkillSnapshot declaration, CancellationToken token) =>
        await ChooseOnUi("Review exact owned component declaration",
            "Only primary files have been read. Authorize only these declared owned-package Markdown reads; this neither enables nor invokes.",
            declaration.Document.ManifestText, declaration.Document.Guidance,
            ["Read only the exact declared owned Markdown components", "Cancel"], token) == 0;

    public async Task<bool> ReviewRename(OwnedSkillRename proposal, string source, string destination, bool recovery, CancellationToken token) =>
        await ChooseOnUi(recovery ? "Review retained package rename recovery" : "Review complete owned package rename",
            RenameDisclosure(proposal, source, destination, recovery), Complete(proposal.Original.Document), Complete(proposal.Renamed),
            ["Continue to separate rename confirmation", "Cancel"], token,
            firstLabel: "Complete original package", secondLabel: "Complete proposed package",
            confirmation: recovery ? null : new("review-rename", proposal.Original.Document.Id, proposal.Original.Document.Version, proposal.Renamed.Id),
            readback: RenameReadback(proposal, source, destination, false)) == 0;

    public async Task<bool> ConfirmRename(OwnedSkillRename proposal, string source, string destination, bool recovery, CancellationToken token) =>
        await ChooseOnUi(recovery ? "Confirm exact rename recovery" : "Confirm exact package rename",
            RenameDisclosure(proposal, source, destination, recovery), Complete(proposal.Original.Document), Complete(proposal.Renamed),
            [recovery ? "Resume only retained rename" : "Rename only this complete package", "Cancel"], token,
            firstLabel: "Complete original package", secondLabel: "Complete proposed package",
            confirmation: recovery ? null : new("confirm-rename", proposal.Original.Document.Id, proposal.Original.Document.Version, proposal.Renamed.Id),
            readback: RenameReadback(proposal, source, destination, true)) == 0;

    private static string RenameReadback(OwnedSkillRename proposal, string source, string destination, bool rename) =>
        $"{proposal.Original.Document.Name}, ID {proposal.Original.Document.Id}, version {proposal.Original.Document.Version}. "
        + $"Source: {source}. New ID: {proposal.Renamed.Id}. Destination: {destination}. Two files. "
        + (rename ? "Publish the new ID and retire the old source in recoverable steps, not an atomic transaction. No overwrite or automatic rollback. "
            : "Continue to the separate rename confirmation. No files change at this stage. ")
        + "Only the manifest ID changes. External references are not retargeted. The new skill is inactive. Nothing is invoked.";

    private static string Complete(OwnedDeclarativeSkillDocument document) =>
        "manifest.yaml\n" + document.ManifestText + "\ninstructions.md\n" + document.Guidance;

    private static string RenameDisclosure(OwnedSkillRename proposal, string source, string destination, bool recovery) =>
        (recovery ? "Resume this saved multi-step rename; effects may already exist.\n" : "Rename this exact saved package, not the editor draft.\n")
        + $"Original: {source}\nNew: {destination}\nOriginal revision: {proposal.Original.Document.RevisionDigest}\nNew revision: {proposal.Renamed.RevisionDigest}\n"
        + "Only the manifest ID changes; version, readable name, capability/input declarations and complete guidance stay unchanged. "
        + "Only manifest.yaml and instructions.md are involved: no reference packages, imports or external/profile writes. "
        + "Saving the new source and retiring the old one are separate recoverable steps, not an atomic transaction. No overwrite, automatic undo or repeat is provided. "
        + "Old reviews and use permission do not move to the new ID. External references stay unchanged. "
        + "The new identity is disabled and requires fresh independent review, enabling and action permission. Nothing is run. "
        + "A pending rename keeps both identities unavailable until explicit recovery. Other packages and unsaved drafts are kept.";
    public async Task<bool> ReviewDeletion(OwnedSkillDeletionSnapshot source, CancellationToken token) =>
        await ChooseOnUi("Review exact owned skill source deletion", DeletionDisclosure(source),
            source.Source.Document.ManifestText, source.Source.Document.Guidance,
            ["Continue to separate deletion confirmation", "Cancel"], token,
            confirmation: new("review-delete", source.Source.Document.Id, source.Source.Document.Version),
            readback: DeletionReadback(source, false)) == 0;

    public async Task<bool> ConfirmDeletion(OwnedSkillDeletionSnapshot source, CancellationToken token) =>
        await ChooseOnUi("Confirm exact owned skill source deletion", DeletionDisclosure(source),
            source.Source.Document.ManifestText, source.Source.Document.Guidance,
            ["Delete only this exact owned source", "Cancel"], token,
            confirmation: new("confirm-delete", source.Source.Document.Id, source.Source.Document.Version),
            readback: DeletionReadback(source, true)) == 0;

    private static string DeletionReadback(OwnedSkillDeletionSnapshot source, bool delete) =>
        $"{source.Source.Document.Name}, ID {source.Source.Document.Id}, version {source.Source.Document.Version}. Destination: {source.Destination}. Two files. "
        + (delete ? "Delete these two files and their empty version directory. No backup or rollback. "
            : "Continue to the separate deletion confirmation. No files are deleted at this stage. ")
        + "Other entries remain. Future use needing this source will be unavailable. External dependents are not exhaustively inventoried. "
        + "Admitted immutable tasks, independent grants, history and audit are unchanged. Nothing is invoked.";

    private static string DeletionDisclosure(OwnedSkillDeletionSnapshot source) =>
        "Delete owned " + source.Source.Document.Name + " (" + source.Source.Document.Id + " " + source.Source.Document.Version
        + ") at " + source.Destination + "?\nExactly manifest.yaml, instructions.md and their now-empty version directory; the ID/root and all other entries remain."
        + "\nDeclared dependency: " + (source.Source.Document.ObservationWorkflow?.ToolDeclaration ?? source.Source.Document.Tool.ToString())
        + "; references: none. Future use that needs this exact source fails closed."
        + " External dependents have not all been inventoried. Already accepted fixed tasks are not cancelled; separate grants, history and audit are neither erased nor renewed."
        + "\nNo reference packages, shared/profile originals, bundled sources, arbitrary paths or broad tree deletion are included. No backup, undo, model, tools or outside disclosure is provided; no observation step runs."
        + " If deletion is partial or uncertain, it stays held for explicit inspection and is never repeated automatically.";

    internal async Task<int> DirtyChoice(bool canSave, Func<bool> privateEligible, CancellationToken token)
    {
        var choice = await ChooseOnUi("Unsaved skill draft",
            canSave ? "Choose Save to save the new version, Discard to discard this in-memory draft, or Cancel to keep the window open. No draft is autosaved."
                : "The original authoring permission expired. Saving is unavailable. Choose Discard to discard this in-memory draft, or Cancel to keep the window open.",
            "", "", canSave ? ["Save", "Discard", "Cancel"] : ["Discard", "Cancel"], token, privateEligible);
        return canSave ? choice : choice == 0 ? 1 : 2;
    }

    internal Task<int> ChooseGuidance(string title, string disclosure, string current, string proposed,
        string[] choices, Func<bool> currentInput, CancellationToken token) =>
        ChooseOnUi(title, disclosure, current, proposed, choices, token, currentInput, "Complete current guidance", "Complete proposed guidance");

    internal Task<int> ChoosePackageGuidance(string title, string disclosure, OwnedDeclarativeSkillDocument current,
        OwnedDeclarativeSkillDocument proposed, string[] choices, Func<bool> currentInput, CancellationToken token) =>
        ChooseOnUi(title, disclosure, current.CompleteText, proposed.CompleteText, choices, token, currentInput,
            "Complete original primary and fixed components", "Complete proposed primary and unchanged components");

    internal async Task<bool> ReviewFixture(OwnedSkillFixtureWorkflow.Preview preview, Func<bool> current, CancellationToken token)
    {
        try
        {
            return await ChooseOnUi("Review SIMULATED skill example",
            "Native v1 only. One local tools-NONE inference after explicit Start. No actual tools, network, effects, grants, history, "
            + "memory, hosted fallback, Save or enablement. Expected assertions stay host-side. Complete source, unchanged fixture and exact "
            + "serialized model input below. Passing is not harmlessness or qualification. Review expires in two minutes.",
            preview.Document.ManifestText + "\n--- instructions.md ---\n" + preview.Document.Guidance + "\n--- EPHEMERAL fixture ---\n" + preview.Fixture.Source,
            preview.Context, ["Start SIMULATED test", "Cancel"], token, current, "Source and fixture (inert data)", "Local tools-none input",
            bindConfirmation: confirm => startFixtureReview = confirm) == 0;
        }
        finally { startFixtureReview = null; }
    }

    internal async Task ShowFixtureResult(OwnedSkillFixtureWorkflow.Result result, Func<bool> current, CancellationToken token) =>
        _ = await ChooseOnUi("SIMULATED skill example result",
            "SIMULATED / " + (result.Passed ? "PASS" : "FAIL")
            + ". This tests example behavior only, not a real observation, safety, qualification or enabling. The result is kept only in memory and is never saved as conversation facts. "
            + "Each assertion uses case-sensitive ordinal comparison. Nothing was saved, enabled or granted.",
            result.Preview.Document.ManifestText + "\n--- instructions.md ---\n" + result.Preview.Document.Guidance
                + "\n--- EPHEMERAL fixture ---\n" + result.Preview.Fixture.Source + "\n--- EXACT LOCAL INPUT ---\n" + result.Preview.Context,
            result.Output, ["Dismiss simulated result"], token, current, "Exact tested source and fixture", "Exact simulated output",
            System.Text.Json.JsonSerializer.Serialize(result.Assertions));

    internal Task<int> ChooseInitial(string title, string disclosure, string manifest, string guidance,
        string[] choices, Func<bool> currentInput, CancellationToken token) =>
        ChooseOnUi(title, disclosure, manifest, guidance, choices, token, currentInput);

    private async Task<int> ChooseOnUi(string title, string disclosure, string manifest, string instructions,
        string[] choices, CancellationToken token, Func<bool>? privateEligible = null,
        string firstLabel = "manifest.yaml", string secondLabel = "instructions.md", string? assertionResults = null,
        Action<Func<bool>>? bindConfirmation = null, OwnedSkillAuthoringCommand? confirmation = null, string? readback = null)
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        { return await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ChooseOnUi(title, disclosure, manifest, instructions, choices, token, privateEligible, firstLabel, secondLabel, assertionResults, bindConfirmation, confirmation, readback)); }
        var current = privateEligible ?? eligible;
        if (!IsNativePresented || !current() || token.IsCancellationRequested) { return -1; }
        if (review is not null || cancelDecision is not null)
        { throw new InvalidOperationException("Finish the current owned skill decision first."); }
        var native = CapturePresentation();
        var result = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool Choose(int value)
        {
            if (!native() || !current() || token.IsCancellationRequested) { return false; }
            var accepted = result.TrySetResult(value);
            review?.Close();
            return accepted;
        }
        bindConfirmation?.Invoke(() => Choose(0));
        var panel = new DockPanel { Margin = new(12) };
        var label = new TextBlock { Text = disclosure, TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(label, Dock.Top);
        panel.Children.Add(label);
        var buttons = new WrapPanel();
        for (var index = 0; index < choices.Length; index++)
        {
            var value = index;
            var button = new Button { Content = choices[index], Margin = new(4) };
            button.Click += (_, _) =>
            {
                if (!Choose(value)) { result.TrySetResult(-1); review?.Close(); }
            };
            buttons.Children.Add(button);
        }
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        var files = new StackPanel { Spacing = 8 };
        foreach (var pair in new[] { (firstLabel, manifest), (secondLabel, instructions) })
        {
            files.Children.Add(new TextBlock { Text = pair.Item1 });
            var source = new TextBox { Text = pair.Item2, IsReadOnly = true, IsUndoEnabled = false,
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 220 };
            AutomationProperties.SetName(source, "Complete exact " + pair.Item1);
            files.Children.Add(source);
        }
        if (assertionResults is not null)
        {
            files.Children.Add(new TextBlock { Text = "Host assertion results (not model output)" });
            var assertions = new TextBox { Text = assertionResults, IsReadOnly = true, IsUndoEnabled = false,
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 160 };
            AutomationProperties.SetName(assertions, "Complete exact host assertion results");
            files.Children.Add(assertions);
        }
        panel.Children.Add(new ScrollViewer { Content = files });
        using var spoken = confirmation is null ? null : BindConfirmation?.Invoke(
            new(confirmation, readback!, () => !result.Task.IsCompleted && native() && current() && !token.IsCancellationRequested, () => Choose(0), token));
        if (Owner is ResponseWindow primary)
        {
            cancelDecision = () => result.TrySetResult(-1);
            using var registration = token.Register(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => result.TrySetResult(-1)));
            try
            {
                primary.ShowNativeReview(panel, title, panel, () => native() && current(),
                    shown => { if (!shown) { result.TrySetResult(-1); } });
                var selected = await result.Task;
                return native() && current() && !token.IsCancellationRequested ? selected : -1;
            }
            finally
            {
                await ConfirmationOperation();
                cancelDecision = null;
                primary.RemoveNativeReview(panel);
                foreach (var source in files.Children.OfType<TextBox>()) { source.Text = string.Empty; }
                files.Children.Clear();
                panel.Children.Clear();
            }
        }
        var dialog = new Window { Title = title, Width = 850, Height = 650 };
        dialog.Content = panel;
        review = dialog;
        dialog.KeyDown += (_, key) =>
        {
            if (key.Key == Avalonia.Input.Key.Escape) { key.Handled = true; dialog.Close(); }
        };
        dialog.Closed += (_, _) => { if (ReferenceEquals(review, dialog)) { review = null; } result.TrySetResult(-1); };
        using var cancellation = token.Register(() => Avalonia.Threading.Dispatcher.UIThread.Post(dialog.Close));
        await dialog.ShowDialog(Owner);
        var choice = await result.Task;
        await ConfirmationOperation();
        // Owner Hide/Close can complete the dialog before updating the owner's own visibility.
        return await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(
            () => native() && current() && !token.IsCancellationRequested ? choice : -1);
    }

    private void OnOwnerClosing(object? sender, WindowClosingEventArgs args) => Closing?.Invoke(this, args);
    private void OnOwnerClosed(object? sender, EventArgs args) => Dispose();
    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        RetireReview();
        Owner.Closing -= OnOwnerClosing;
        Owner.Closed -= OnOwnerClosed;
        presentation.Dispose();
        if (Owner is ResponseWindow primary) { primary.RemoveHostedView(this); }
        else if (Owner is OwnedSkillEditorWindow) { Owner.Close(); }
    }
}
