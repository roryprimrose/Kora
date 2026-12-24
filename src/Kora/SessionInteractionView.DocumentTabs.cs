using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

using Kora.Core.Presentation;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private readonly List<SessionDocumentTab> documentTabs = [];
    private bool selectingDocumentTab;
    private long documentTabRevision;
    private DetailContentReference? openingDocumentReference;
    private DetailContentReference? SelectedDocumentReference => permissionReader?.Reference ?? permissions?.Tab.Reference
        ?? activeDetails?.Reference ?? activeEvidenceReference ?? openingDocumentReference;
    internal Func<SessionContentTab, Func<bool>, Task>? ReopenHostDocumentAsync { get; set; }

    private bool AdmitDocumentTab(SessionDocumentTab candidate)
    {
        if (documentTabs.Any(tab => tab == candidate)) { return true; }
        if (documentTabs.Count == NativeDetailProfile.MaximumOpenViewers)
        {
            observedModel?.ReportDetailPresentationFailure(new InvalidOperationException(
                "Eight document tabs are already open. Close an exact tab before opening another item."));
            return false;
        }
        documentTabs.Add(candidate);
        return true;
    }

    private void ClearDocumentTabs()
    {
        Interlocked.Increment(ref documentTabRevision);
        openingDocumentReference = null;
        documentTabs.Clear();
        readingPositions.Clear();
        PresentDocumentTabs();
    }

    private void PresentDocumentTabs(DetailContentReference? selected = null)
    {
        selectingDocumentTab = true;
        try
        {
            DocumentTabs.Items.Clear();
            var authority = observedModel?.SelectedSessionRecord?.Authority;
            foreach (var tab in documentTabs.Where(tab => tab.Session == authority?.SessionId
                && (tab is not PermissionsTab scoped || scoped.Authority == authority)))
            {
                var title = new TextBlock { Text = tab.Title, MaxWidth = 220, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
                var open = new Button { Name = "OpenDocumentTab", Content = title, Tag = tab };
                Avalonia.Automation.AutomationProperties.SetName(open, tab is PermissionsTab
                    ? "Conversation permissions" : "Read exact document tab " + tab.Title);
                open.Click += OnOpenDocumentTab;
                var close = new Button { Name = "CloseDocumentTab", Content = "x", Tag = tab, Margin = new(6, 0, 0, 0) };
                Avalonia.Automation.AutomationProperties.SetName(close, "Close document tab " + tab.Title);
                close.Click += OnCloseDocumentTab;
                var header = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { open, close } };
                var item = new TabItem { Header = header, Tag = tab };
                DocumentTabs.Items.Add(item);
                if (selected == tab.Reference) { DocumentTabs.SelectedItem = item; }
            }
            if (selected is null) { DocumentTabs.SelectedIndex = -1; }
            DocumentTabs.IsVisible = DocumentTabs.ItemCount > 0;
            observedModel?.SetDocumentTabAvailability(DocumentTabs.ItemCount > 0);
        }
        finally { selectingDocumentTab = false; }
    }

    private bool IsCurrentTabButton(Button button) => DocumentTabs.Items.OfType<TabItem>()
        .Any(item => item.Header is StackPanel header && header.Children.Contains(button));

    private void OnCloseDocumentTab(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button { Tag: SessionDocumentTab tab, IsEffectivelyVisible: true } button || !IsCurrentTabButton(button)
            || !documentTabs.Any(item => ReferenceEquals(item, tab))
            || observedModel?.SelectedSessionRecord?.Authority.SessionId != tab.Session) { return; }
        args.Handled = true;
        Interlocked.Increment(ref documentTabRevision);
        documentTabs.Remove(tab);
        if (tab is PermissionReaderTab && permissions is { } presentation)
        {
            if (permissionReader == tab || DocumentTabs.SelectedItem is TabItem item && ReferenceEquals(item.Tag, tab))
            { ShowPermissionInventory(presentation); }
            else { PresentDocumentTabs(SelectedDocumentReference); FocusDocumentTab(); }
            return;
        }
        if (tab is PermissionsTab && permissions?.Tab == tab)
        {
            HideDetailsAndRestoreFocus();
            if (DocumentTabs.ItemCount > 0) { RevealRemainingTabs(); }
            return;
        }
        if (activeDetails?.Reference == tab.Reference || activeEvidenceReference == tab.Reference
            || openingDocumentReference == tab.Reference) { HideDetails(); }
        readingPositions.Remove(tab.Reference);
        PresentDocumentTabs(SelectedDocumentReference);
        if (!DetailsVisible && DocumentTabs.Items.OfType<TabItem>().Any(item => item.Tag is PermissionsTab))
        { RevealRemainingTabs(); }
        else if (DetailsVisible) { FocusDocumentTab(); }
    }

    private void RevealRemainingTabs()
    {
        DetailsHeading.Text = "Details";
        RevealDetails();
        DocumentTabs.Focus();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native tab selection boundary; failures are reported through the exact session presenter.")]
    private async void OnDocumentTabChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (selectingDocumentTab || !ReferenceEquals(args.Source, DocumentTabs)
            || DocumentTabs.SelectedItem is not TabItem { Tag: SessionDocumentTab tab })
        { return; }
        await (Operation = OpenDocumentTabAsync(tab));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native tab activation boundary; failures are reported through the exact session presenter.")]
    private async void OnOpenDocumentTab(object? sender, RoutedEventArgs args)
    {
        args.Handled = true;
        if (sender is Button { Tag: SessionDocumentTab tab, IsEffectivelyVisible: true } button && IsCurrentTabButton(button))
        { await (Operation = OpenDocumentTabAsync(tab)); }
    }

    private async Task OpenDocumentTabAsync(SessionDocumentTab tab)
    {
        if (!documentTabs.Any(item => ReferenceEquals(item, tab))
            || activeDetails?.Reference == tab.Reference || activeEvidenceReference == tab.Reference
            || observedModel is not { } model || model.SelectedSessionRecord?.Authority.SessionId != tab.Session
            || TopLevel.GetTopLevel(this) is not ResponseWindow window)
        { return; }
        if (tab is PermissionsTab scoped)
        {
            if (model.SelectedSessionRecord?.Authority != scoped.Authority) { return; }
            await OpenConversationPermissionsAsync(model, window.CaptureSessionWorkspacePresentation());
            return;
        }
        if (tab is PermissionReaderTab reader)
        {
            if (permissions is not { } presentation || presentation.Tab != reader.Owner || !presentation.Admitted()) { return; }
            Interlocked.Increment(ref documentTabRevision);
            await presentation.View.OpenDocumentAsync(reader.Row, reader.Path);
            return;
        }
        HideDetails();
        openingDocumentReference = tab.Reference;
        var revision = Interlocked.Read(ref documentTabRevision);
        var sourceAdmission = model.CaptureNavigationEligibility();
        var presentationAdmission = window.CaptureSessionWorkspacePresentation();
        bool Admitted() => revision == Interlocked.Read(ref documentTabRevision)
            && sourceAdmission() && presentationAdmission();
        try
        {
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
            if (!Admitted()) { throw new OperationCanceledException("The original document tab activation was retired."); }
            PresentDocumentTabs(tab.Reference);
            DetailsHeading.Text = "Reading exact document";
            DetailsContent.Content = new TextBlock { Text = "Revalidating the original source. No retained body has been restored." };
            RevealDetails();
            if (tab is SessionContentTab { Origin: DetailContentOrigin.EmbeddedDocument
                or DetailContentOrigin.FinalizedResponse or DetailContentOrigin.RetrievedWebResult } hostTab)
            {
                await (ReopenHostDocumentAsync ?? throw new InvalidOperationException("The exact host document resolver is not composed."))(
                    hostTab, Admitted);
            }
            else { await model.ReopenDocumentTabAsync(tab, Admitted); }
            if (openingDocumentReference == tab.Reference && activeDetails is null && activeEvidenceReference is null)
            { HideDetails(); }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or InvalidDataException or ArgumentException or OperationCanceledException)
        {
            if (revision == Interlocked.Read(ref documentTabRevision)) { HideDetails(); }
            model.ReportDetailPresentationFailure(exception);
        }
        finally
        {
            if (revision == Interlocked.Read(ref documentTabRevision)) { openingDocumentReference = null; }
        }
    }

    private void PrepareDocumentReader(DetailContentReference reference)
    {
        if (openingDocumentReference is { } pending && pending != reference)
        {
            Interlocked.Increment(ref documentTabRevision);
            openingDocumentReference = null;
        }
        HideDetails(retireDocumentSelection: false);
    }
}
