using Avalonia.Controls;

using Kora.Application.Interaction;
using Kora.Core.Authorization;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private sealed record PermissionsTab(WorkSessionAuthorization Authority)
        : SessionDocumentTab(new(new(Guid.NewGuid()), Authority.Generation.Value), "Permissions", Authority.SessionId);

    private sealed record PermissionReaderTab(PermissionsTab Owner, PermissionGrantRow Row, string? Path, string Title)
        : SessionDocumentTab(new(new(Guid.NewGuid()), Owner.Authority.Generation.Value), Title, Owner.Session);

    private sealed record PermissionPresentation(PermissionsTab Tab, ExactGrantsView View, Func<bool> Admitted, Action Close);

    private PermissionPresentation? permissions;
    private PermissionReaderTab? permissionReader;
    private long permissionLifetime;
    internal bool HasConversationPermissions => permissions is not null;

    internal Func<bool> CapturePermissionLifetime()
    {
        var revision = Interlocked.Read(ref permissionLifetime);
        return () => revision == Interlocked.Read(ref permissionLifetime);
    }

    private Task OpenConversationPermissionsAsync(SessionsViewModel model, Func<bool> presented)
    {
        var revision = Interlocked.Increment(ref documentTabRevision);
        var presentation = ConversationPresentationRevision;
        return model.OpenConversationPermissionsAsync(() => revision == Interlocked.Read(ref documentTabRevision)
            && presentation == ConversationPresentationRevision && ReferenceEquals(model, observedModel) && presented());
    }

    internal bool ShowConversationPermissions(ExactGrantsView view, Func<bool> admitted, Action close)
    {
        if (!admitted() || observedModel?.SelectedSessionRecord?.Authority is not { IsActive: true } authority)
        { return false; }
        var tab = documentTabs.OfType<PermissionsTab>().SingleOrDefault(item => item.Authority == authority)
            ?? new PermissionsTab(authority);
        if (!AdmitDocumentTab(tab)) { return false; }
        if (permissions is { } current)
        {
            if (!ReferenceEquals(current.View, view) || !current.Admitted() || current.Tab != tab) { return false; }
            ShowPermissionInventory(current);
            return true;
        }

        HideDetails();
        if (!admitted()) { return false; }
        var presentation = new PermissionPresentation(tab, view, admitted, close);
        permissions = presentation;
        view.PresentConversationDocument = (row, path, title) => PresentPermissionReader(presentation, row, path, title);
        view.ClearConversationDocuments = () => ClearPermissionReaders(presentation);
        DetailsContent.Content = view;
        PresentDocumentTabs(tab.Reference);
        RevealDetails();
        FocusDocumentTab();
        return ReferenceEquals(permissions, presentation) && admitted();
    }

    private void ShowPermissionInventory(PermissionPresentation presentation)
    {
        presentation.View.ShowConversationInventory();
        if (!ReferenceEquals(permissions, presentation) || !presentation.Admitted()) { return; }
        permissionReader = null;
        PresentDocumentTabs(presentation.Tab.Reference);
        FocusDocumentTab();
    }

    private bool PresentPermissionReader(PermissionPresentation presentation, PermissionGrantRow row, string? path, string title)
    {
        if (!ReferenceEquals(permissions, presentation) || !presentation.Admitted()) { return false; }
        var tab = documentTabs.OfType<PermissionReaderTab>().FirstOrDefault(item =>
            ReferenceEquals(item.Row, row) && string.Equals(item.Path, path, StringComparison.Ordinal))
            ?? new PermissionReaderTab(presentation.Tab, row, path, title);
        if (!AdmitDocumentTab(tab)) { return false; }
        permissionReader = tab;
        PresentDocumentTabs(tab.Reference);
        FocusDocumentTab();
        return ReferenceEquals(permissions, presentation) && presentation.Admitted();
    }

    private void ClearPermissionReaders(PermissionPresentation presentation)
    {
        if (!ReferenceEquals(permissions, presentation)) { return; }
        permissionReader = null;
        if (documentTabs.RemoveAll(item => item is PermissionReaderTab) != 0)
        { PresentDocumentTabs(presentation.Tab.Reference); }
    }

    private void RetireConversationPermissions(bool notifyOwner = true)
    {
        if (permissions is not { } presentation) { return; }
        Interlocked.Increment(ref permissionLifetime);
        permissions = null;
        permissionReader = null;
        presentation.View.PresentConversationDocument = null;
        presentation.View.ClearConversationDocuments = null;
        documentTabs.RemoveAll(item => item is PermissionReaderTab);
        DetailsContent.Content = null;
        if (notifyOwner) { presentation.Close(); }
        PresentDocumentTabs();
    }

    internal void RemoveConversationPermissions(ExactGrantsView view)
    {
        if (!ReferenceEquals(permissions?.View, view)) { return; }
        RetireConversationPermissions(notifyOwner: false);
        HideDetails();
    }

    internal void RevokeConversationPermissions(HostId<SessionIdentity> session)
    {
        if (permissions?.Tab.Session == session) { HideDetails(); }
        if (documentTabs.RemoveAll(item => item is PermissionsTab && item.Session == session) != 0
            && observedModel?.SelectedSessionRecord?.Authority.SessionId == session)
        { PresentDocumentTabs(SelectedDocumentReference); }
    }

    private void FocusDocumentTab()
    {
        if (DocumentTabs.SelectedItem is TabItem { Header: StackPanel header }
            && header.Children[0] is Button button)
        {
            UpdateLayout();
            button.BringIntoView();
            button.Focus();
        }
    }
}
