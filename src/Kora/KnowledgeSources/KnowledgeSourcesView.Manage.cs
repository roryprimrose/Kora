using Avalonia.Controls;
using Kora.Application.KnowledgeSources;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;

namespace Kora.KnowledgeSources;

internal sealed partial class KnowledgeSourcesView
{
    private readonly bool spokenManagementPresentation;
    private readonly TimeProvider managementTime;
    private ManageReview? manageReview;
    private Func<bool>? manageOperationCurrent;
    private sealed record ManageReview(KnowledgeSource Source, string Operation, RequestOrigin Origin,
        DateTimeOffset ReviewedAt, Func<bool> Current)
    {
        internal bool ReadbackComplete { get; set; }
    }

    internal Task OpenManageAsync(KnowledgeSourceManageCommand command, KnowledgeSourceManageCommand.Authority authority) =>
        RunAsync(async () =>
        {
            if (!authority.IsCurrent() || !Eligible() || command.Invalid
                || HostActivity.RequireCurrent().Request.Origin != authority.Origin)
            { throw new InvalidOperationException("Source management admission changed."); }
            switch (command.Operation)
            {
                case "disable":
                case "remove": await ReviewManageAsync(command, authority); break;
                case "confirm": await ConfirmManageAsync(authority); break;
                case "cancel":
                    RetirePresentation();
                    status.Text = "Source change cancelled. Nothing was changed.";
                    break;
                default: throw new InvalidDataException("Unknown source management operation.");
            }
        }, authority.Origin, management: true);

    private async Task ReviewManageAsync(KnowledgeSourceManageCommand command, KnowledgeSourceManageCommand.Authority authority)
    {
        RetirePresentation();
        var generation = epoch;
        var selected = presentation.Capture();
        var exact = await manager.SelectForManagementAsync(command.Name,
            () => Eligible() && authority.IsCurrent() && generation == epoch, lifetime.Token);
        sources.ItemsSource = new[] { exact };
        sources.SelectedItem = exact;
        generation = epoch;
        var reviewedAt = managementTime.GetUtcNow();
        bool Current() => authority.IsCurrent() && OriginalEligible() && selected() && generation == epoch
            && managementTime.GetUtcNow() >= reviewedAt && managementTime.GetUtcNow() - reviewedAt < TimeSpan.FromMinutes(2);
        var pending = new ManageReview(exact, command.Operation, authority.Origin, reviewedAt, Current);
        manageReview = pending;
        var readback = command.Operation is "disable"
            ? $"Turn off source '{exact.Name}'? Answers stop using it now. The saved copy is kept. Refresh turns it back on."
            : $"Remove source '{exact.Name}'? Kora deletes its saved copy, {exact.StoredBytes} bytes, and its limits. "
                + "Your original files are unchanged. There is no undo.";
        readback += " Within 2 minutes, say source manage confirm or source manage cancel.";
        review.Children.Add(new TextBlock { Text = readback, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        if (authority.Origin == RequestOrigin.LocalUi)
        {
            review.Children.Add(Button("Confirm source change", () => ConfirmManageAsync(
                new(RequestOrigin.LocalUi, Eligible, static (_, _, _) => Task.FromResult<bool?>(null)))));
        }
        review.Children.Add(Button("Cancel source change", () =>
        {
            RetirePresentation();
            status.Text = "Source change cancelled. Nothing was changed.";
            return Task.CompletedTask;
        }));
        bool? reply;
        try
        {
            reply = await authority.Readback(readback,
                () => Current() && ReferenceEquals(manageReview, pending), lifetime.Token);
            if (!Current() || !ReferenceEquals(manageReview, pending))
            { throw new InvalidOperationException("Source review changed during readback."); }
            pending.ReadbackComplete = true;
        }
        catch { RetirePresentation(); throw; }
        if (reply == false)
        {
            RetirePresentation();
            status.Text = "Source change cancelled. Nothing was changed.";
        }
        else if (reply == true) { await ConfirmManageAsync(authority); }
        else { status.Text = "Source change reviewed. Confirm or cancel within 2 minutes."; }
    }

    private async Task ConfirmManageAsync(KnowledgeSourceManageCommand.Authority authority)
    {
        var pending = manageReview;
        manageReview = null;
        if (pending is null || !pending.ReadbackComplete || !pending.Current() || !authority.IsCurrent()
            || pending.Origin != authority.Origin)
        { throw new InvalidOperationException("The source review expired or changed. Review the exact source again."); }
        bool Current() => pending.Current() && authority.IsCurrent() && Eligible();
        manageOperationCurrent = Current;
        try
        {
            if (pending.Operation is "disable")
            { await manager.DisableAsync(pending.Source, Current, lifetime.Token); }
            else { await manager.RemoveAsync(pending.Source, pending.ReviewedAt, Current, lifetime.Token); }
        }
        finally { manageOperationCurrent = null; }
        RetirePresentation();
        sources.ItemsSource = null;
        status.Text = pending.Operation is "disable"
            ? "Source turned off. Its copy is kept. Refresh it to use it again."
            : "Source removed. Your original files weren't changed.";
    }
}
