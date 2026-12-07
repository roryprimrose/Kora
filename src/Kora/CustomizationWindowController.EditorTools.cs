using System.ComponentModel;

using Avalonia.Controls;

using Kora.Application.Voice;
using Kora.Core.Artifacts;
using Kora.Core.Customizations;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora;

// Find, Go to line and dictation in the source box. Each one stays tied to the item, file and text it started with.
internal sealed partial class CustomizationWindowController
{
    private CustomizationBodyDictation? bodyDictation;

    private void BindEditorTools(CustomizationView opened)
    {
        opened.BindBufferFind(() => CaptureEditorTool(opened), main);
        opened.BindGoToLine(() => CaptureEditorTool(opened));
        bodyDictation = new(opened, dictation ?? main.ComposerDictation, CaptureBodyDictation, exception =>
        {
            CustomizationFailed(logger, exception.GetType().Name);
            if (ReferenceEquals(window, opened)) { opened.Status.Text = "Dictation stopped because something went wrong. Nothing was inserted or saved."; }
        });
        opened.SetBodyDictation(bodyDictation);
    }

    private Func<bool>? CaptureEditorTool(CustomizationView opened)
    {
        if (disposed || busy || closing || lifetime?.IsCancellationRequested != false || !ReferenceEquals(window, opened)
            || !opened.IsNativePresented || !opened.Editor.IsVisible
            || !ReferenceEquals(TopLevel.GetTopLevel(opened.Editor), opened.Owner)
            || source is not { } selected || selected.Kind == CustomizationKind.McpServer || selectedFile is not { } file)
        { return null; }
        var revision = draftRevision;
        var owner = ownerRevision;
        var eligible = main.CaptureInstructionEditorEligibility();
        var native = opened.CapturePresentation();
        bool Current() => !disposed && !busy && !closing && lifetime?.IsCancellationRequested == false
            && ReferenceEquals(window, opened) && native() && ownsHost() && opened.Editor.IsVisible
            && ReferenceEquals(TopLevel.GetTopLevel(opened.Editor), opened.Owner)
            && ownershipRevision() == owner && eligible() && ReferenceEquals(source, selected)
            && string.Equals(selectedFile, file, StringComparison.Ordinal) && revision == draftRevision;
        return Current() ? Current : null;
    }

    private CustomizationBodyDictation.Binding? CaptureBodyDictation(INotifyPropertyChanged target)
    {
        if (disposed || busy || lifetime is not { IsCancellationRequested: false } active || window is not { } opened
            || source is not { IsReadOnly: false } selected || selected.Kind == CustomizationKind.McpServer
            || baseline?.RecoveryDetails is not null || selectedFile is not { } file
            || opened.Editor.IsReadOnly || !opened.Editor.IsEnabled || !opened.Editor.IsVisible)
        { throw new InvalidOperationException("Select an item you can edit, then put the cursor where the text should go."); }
        var text = opened.Editor.Text ?? string.Empty;
        var primary = string.Equals(file, selected.PrimaryFile, StringComparison.Ordinal);
        var bom = draft.SingleOrDefault(item => string.Equals(item.Name, file, StringComparison.Ordinal))?.HasBom ?? false;
        var body = primary ? ParseDefinition(selected, text, bom).Body : text;
        var start = Math.Min(opened.Editor.SelectionStart, opened.Editor.SelectionEnd);
        var end = Math.Max(opened.Editor.SelectionStart, opened.Editor.SelectionEnd);
        if (start == end) { start = end = opened.Editor.CaretIndex; }
        if (start < text.Length - body.Length || end > text.Length)
        { throw new InvalidOperationException("Put the cursor in the main text, below the settings at the top of the file."); }
        var revision = draftRevision;
        var original = baseline;
        var owner = ownerRevision;
        var channel = main.CaptureInstructionBodyDictationEligibility();
        var request = HostRequest.Create(RequestOrigin.ActivatedVoice);
        var native = opened.CapturePresentation();
        var cancellation = active.Token;
        bool SourceCurrent() => !disposed && !busy && !cancellation.IsCancellationRequested && ReferenceEquals(window, opened)
            && native() && ownsHost() && ownershipRevision() == owner && channel()
            && ReferenceEquals(source, selected) && ReferenceEquals(baseline, original)
            && string.Equals(selectedFile, file, StringComparison.Ordinal);
        bool Current() => SourceCurrent() && revision == draftRevision;
        string Proposed(string literal)
        {
            if (literal.Length > VoiceInputLimits.MaximumTranscriptCharacters)
            { throw new InvalidDataException("That's too much dictated text to insert at once. Nothing was inserted."); }
            var proposed = text[..start] + literal + text[end..];
            if (primary) { _ = ParseDefinition(selected, proposed, bom); }
            return proposed;
        }
        async Task<bool> Verify(CancellationToken token)
        {
            try { await management.RequireUnchangedSource(selected, original, Current, token); }
            catch (InvalidOperationException)
            {
                if (ReferenceEquals(window, opened))
                { opened.Status.Text = "Dictation stopped because the file changed or can't be checked right now. Nothing was inserted."; }
                return false;
            }
            return Current();
        }
        var dictationTarget = new ComposerDictationTarget(target, body, request, Current, (literal, admitted) =>
        {
            if (!Current() || !admitted()) { return false; }
            var proposed = Proposed(literal);
            return bodyDictation!.Publish(() =>
            {
                opened.Editor.Text = proposed;
                var published = revision + 1;
                var completed = SourceCurrent() && draftRevision == published && admitted()
                    && string.Equals(opened.Editor.Text, proposed, StringComparison.Ordinal);
                if (!completed && main.CanRevealPrivatePresentation && ReferenceEquals(window, opened)
                    && draftRevision == published && string.Equals(opened.Editor.Text, proposed, StringComparison.Ordinal))
                { opened.Editor.Text = text; }
                return completed;
            });
        }, ComposerDictationDestination.OwnedInstructionBody);
        return new(dictationTarget, request, Current, Verify, Proposed,
            $"Dictating into {selected.Name}" + (start == end ? " at the cursor." : " over the selected text."), cancellation);
    }

    private static ArtifactFileDocument ParseDefinition(CustomizationSource item, string text, bool bom)
    {
        var category = item.Scope == CustomizationScope.Kora ? "kora-profile"
            : item is { Scope: CustomizationScope.User, Kind: CustomizationKind.Instruction } ? "profile-instruction" : "user-profile";
        try
        {
            return ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(text, bom), CustomizationLayout.ArtifactKind(item.Kind),
                category, item.Name);
        }
        catch (InvalidDataException exception)
        { throw new InvalidDataException("Fix the settings at the top of the file before dictating. " + exception.Message, exception); }
    }

    private async Task<bool> ReleaseBodyDictation()
    {
        if (bodyDictation is null) { return true; }
        try
        {
            await bodyDictation.CancelAndRelease();
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            CustomizationFailed(logger, exception.GetType().Name);
            window?.Status.Text = $"{AssistantNameDisplay.Current.Name} could not confirm that the microphone is off. The window stays open and keeps your changes. No safe close is available until the microphone has finished stopping.";
            return false;
        }
    }
}
