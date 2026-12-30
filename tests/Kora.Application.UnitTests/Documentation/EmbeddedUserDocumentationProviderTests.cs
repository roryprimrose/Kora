using System.Text;
using System.Text.RegularExpressions;

using AwesomeAssertions;
using AwesomeAssertions.Execution;

using Kora.Application.Documentation;
using Kora.Application.Configuration;
using Kora.Core.Configuration;
using Kora.Core.Commands;

namespace Kora.Application.UnitTests.Documentation;

public sealed class EmbeddedUserDocumentationProviderTests
{
    private static readonly string[] PresenceStates =
        ["information", "listening", "calculating", "waiting", "executing", "success", "failure"];

    [Fact]
    public void TrayGuideKeepsFreshExpiredRequestsAndExplicitAnswerAcknowledgementsSeparate()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "sessions-window", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("## Review expired local text as a new ordinary request")
            .And.Contain("## Answers not marked reviewed")
            .And.Contain("**Send as new request (on this device)**")
            .And.Contain("**Mark reviewed**")
            .And.Contain("Opening, rendering, polling, browsing and paging never mark anything automatically")
            .And.Contain("does not Resume a Done conversation, renew retention, send model input, change grants, dispatch work");
    }

    [Fact]
    public void ExpiredOrdinaryGuideKeepsFreshConfirmationDeadlineIndependentHoldsAndSourceReviewSeparate()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "sessions-window", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("## Review expired local text as a new ordinary request")
            .And.Contain("pre-dispatch **Denied / ContextExpired**")
            .And.Contain("validation does not restart the clock")
            .And.Contain("historical source attribution separate from its fresh native initiator")
            .And.Contain("Reusing an expired request's saved text stays a native fresh-request review; replaying expired text by voice is intentionally unavailable.")
            .And.Contain("**Resume sending**")
            .And.Contain("**Resume after a problem**")
            .And.Contain("cannot clear either hold or renew old authority")
            .And.Contain("cannot be combined with a one-task output choice")
            .And.Contain("pending-only clear neither renews nor replays it");
    }

    [Fact]
    public void ClarificationGuideSeparatesExactBoundedHistoricalReadingFromLiveAuthority()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "reviewed-context", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("Show clarification exchange").And.Contain("More exchange records")
            .And.Contain("50 records / 65536 bytes").And.Contain("same fixed snapshot")
            .And.Contain("Only exact session/request/task matches")
            .And.Contain("metadata-only, redacted and unavailable")
            .And.Contain("Pending, cancelled and expired")
            .And.Contain("never live answer or approval controls")
            .And.Contain("does not submit historical answers")
            .And.Contain("Activity reader remains separate");
    }

    [Fact]
    public void Caption_word_emphasis_guide_separates_saved_preference_from_qualification_and_independent_selection()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .SettingsGuide();
        guide.Should().Contain("settings.responses.presentation.speech-text-word-emphasis")
            .And.Contain("**Word emphasis is unavailable in this build:**")
            .And.Contain("**Clear saved word emphasis**")
            .And.Contain("**Show spoken words**")
            .And.NotContain("**Caption word emphasis**")
            .And.NotContain("`set settings.responses.presentation.speech-text-word-emphasis to true`")
            .And.Contain("never estimates timings")
            .And.Contain("never replaces your keyboard/pointer selection")
            .And.Contain("**PREVIOUS SPEECH** has no active word");
        SpeechTextCommand.Parse("set settings.responses.presentation.speech-text-word-emphasis to true", "Kora")!.CaptionValue
            .Should().Be(new Kora.Core.Voice.SpeechCaptionValue.WordEmphasis(true));
    }

    [Fact]
    public void StorageGuideIsEmbeddedLinkedAndSeparatesRoamingContentFromLocalAuthorityAndHistory()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        pages.Single(page => string.Equals(page.Id, "readme", StringComparison.Ordinal)).Markdown.Should().Contain("(data-storage.md)");
        pages.Single(page => string.Equals(page.Id, "privacy-safety-and-logs", StringComparison.Ordinal)).Markdown.Should().Contain("(data-storage.md)");
        var guide = pages.Single(page => string.Equals(page.Id, "data-storage", StringComparison.Ordinal));
        guide.Title.Should().Be("Data storage and roaming profiles");
        guide.Markdown.Should().Contain("%LOCALAPPDATA%\\Kora")
            .And.Contain("%APPDATA%\\Kora")
            .And.Contain("saved in that session's private storage")
            .And.Contain("does not run its own synchronisation service")
            .And.Contain("independent conversations and work")
            .And.Contain("Not all files or");
    }

    [Fact]
    public void DocumentInteractionGuideDescribesExactLocalNavigationReadOnlySortingAndUnavailableProfile()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "responses-and-calls", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("**Go to heading**").And.Contain("Enter or Space")
            .And.Contain("external links require separate review")
            .And.Contain("Ctrl+Home/End").And.Contain("ordinal text")
            .And.Contain("Equal values keep original order")
            .And.Contain("**Reset table order**").And.Contain("never edits the answer")
            .And.Contain("No table action copies content")
            .And.Contain("unavailable table profile still shows the complete source")
            .And.Contain("do not enable an unqualified profile");
    }

    [Fact]
    public void FinalDocumentGuideSeparatesLocalReadingFromClipboardAndExternalNavigationConfirmation()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        pages.Single(page => string.Equals(page.Id, "code-highlighting", StringComparison.Ordinal)).Markdown
            .Should().Contain("Select literal code").And.Contain("programmatic copy remain blocked")
            .And.Contain("Unavailable Markdown profiles");
        pages.Single(page => string.Equals(page.Id, "responses-and-calls", StringComparison.Ordinal)).Markdown
            .Should().Contain("Review external link").And.Contain("Open this exact")
            .And.Contain("Generated links remain untrusted").And.Contain("offline/local-only");
    }

    [Fact]
    public void TwoSourceSkillExampleUsesOnlyAdmittedDeclarativePageToolAndExactCommands()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        var guide = pages.Single(page => string.Equals(page.Id, "tools-and-built-in-skills", StringComparison.Ordinal)).Markdown;
        const string start = "```markdown\n---\nname: two-source-comparison";
        var normalized = guide.Replace("\r\n", "\n", StringComparison.Ordinal);
        var offset = normalized.IndexOf(start, StringComparison.Ordinal);
        offset.Should().BeGreaterThanOrEqualTo(0);
        var text = normalized[(offset + "```markdown\n".Length)..].Split("```", StringSplitOptions.None)[0];
        var snapshot = Kora.Core.Skills.SharedSkillSnapshot.Parse(Guid.NewGuid(), "two-source-comparison\\SKILL.md",
            Encoding.UTF8.GetBytes(text), false);
        snapshot.DeclaredTools.Should().Equal(Kora.Core.Network.WebPageCapability.Id);
        snapshot.UnavailableReasons.Should().Equal("declared-tools-unavailable");
        snapshot.Text.Should().Contain("Cite each source URL").And.Contain("either source is missing or failed");
        var commands = pages.CommandGuide();
        commands.Should().Contain("tool skill second address https://example.net/")
            .And.Contain("tool skill clear second address")
            .And.Contain("three serial model rounds")
            .And.Contain("Stop and close reviewed use");
    }

    [Fact]
    public void RegisteredSettingGuideDescribesTheClosedUnifiedOperationAndMandatoryChannelExceptions()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        var guide = pages.Single(page => string.Equals(page.Id, "setting-proposals", StringComparison.Ordinal)).Markdown;
        foreach (var descriptor in Kora.Core.Configuration.RegisteredSettings.RegisteredSettingRegistry.Settings)
        {
            guide.Should().Contain(descriptor.Id);
        }
        guide.Should().Contain("**Inspect setting suggestions...**").And.Contain("**Apply setting change**")
            .And.Contain("**Cancel setting review**").And.Contain("both").And.Contain("desired/effective")
            .And.Contain("Only one native setting review").And.Contain("original local UI request")
            .And.Contain("Unconfirmed").And.Contain("not success or rollback")
            .And.Contain("No new static setting aliases").And.Contain("Unqualified/unavailable models remain unavailable");
        guide.Should().Contain("2-8").And.Contain("3072 UTF-16").And.Contain("LF")
            .And.Contain("**Review this setting change**").And.Contain("initially unselected")
            .And.Contain("inspect the same original answer again").And.Contain("independent");
        guide.Should().Contain("review response timeout suggestion").And.Contain("confirm response timeout change")
            .And.Contain("cancel response timeout review").And.Contain("not a provider/request deadline")
            .And.Contain("Other appearance settings stay");
        guide.Should().Contain("reset <exact ID>").And.Contain("model-supplied default")
            .And.Contain("companion unchanged").And.Contain("unsaved default").And.Contain("saves **Hybrid**")
            .And.Contain("already equals the default").And.Contain("no model undo authority");
    }

    [Fact]
    public void TrayGuideDescribesGroupedNavigationAndRelocatedSpecialistLinks()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        var tray = pages.Single(page => string.Equals(page.Id, "windows-and-tray", StringComparison.Ordinal)).Markdown;
        tray.Should().Contain("These ten root rows")
            .And.Contain("**Kora Customizations**")
            .And.Contain("immediately below Sessions")
            .And.Contain("Show Kora is bold as the default action")
            .And.Contain("Double-click: also show or activate Kora, never Settings")
            .And.Contain("There is no Stop speaking entry")
            .And.NotContain("**Voice & audio**")
            .And.Contain("**Help**")
            .And.Contain("**Customizations** opens the instruction/prompt editor, skill-package inspection and knowledge sources")
            .And.Contain("**New session**")
            .And.Contain("**Attachments > Find attachments across sessions...**")
            .And.NotContain("**Sessions > Retained attachments...**")
            .And.NotContain("Question diagnostics")
            .And.NotContain("**Tray > Compact selected-session conversation**")
            .And.NotContain("**Tray > Preview file")
            .And.NotContain("**Tray > Return to current question**")
            .And.NotContain("**New request...**")
            .And.NotContain("**Sessions...**")
            .And.NotContain("**Customizations...**")
            .And.NotContain("**Settings...**")
            .And.NotContain("**Choose microphone...**")
            .And.NotContain("**Speech & audio settings...**")
            .And.NotContain("**Evidence & diagnostics...**");
        var settings = pages.SettingsGuide();
        settings.Should().Contain("Open **Permissions** in the sidebar")
            .And.Contain("**Conversation permissions** shield").And.Contain("**Manage saved permissions**")
            .And.Contain("Closing a tab doesn't remove a permission")
            .And.NotContain("**Include used and removed permissions**")
            .And.NotContain("**Troubleshooting filters**")
            .And.Contain("**All types**").And.Contain("**Details > Permission history**")
            .And.Contain("**Always** and **Never** stay saved")
            .And.Contain("Choose **Add website address rule** above the list")
            .And.Contain("A rule matches an address; it doesn't give Kora permission to read the page")
            .And.NotContain("**+** beside **Websites**").And.Contain("**Refresh permissions**")
            .And.NotContain("**Group permissions by**")
            .And.NotContain("**Settings > Approvals")
            .And.NotContain("double-clicking the tray icon")
            .And.NotContain("bold **Settings...**");
    }

    [Fact]
    public void AdaptiveInteractionGuideSeparatesPresentedPageNavigationFromMatchingAndApproval()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        var windows = pages.Single(page => string.Equals(page.Id, "sessions-window", StringComparison.Ordinal)).Markdown;
        windows.Should().Contain("## Expand and collapse the interaction window")
            .And.Contain("select the third session")
            .And.Contain("Positions count from the top")
            .And.Contain("read-only, never live answer or approval buttons")
            .And.Contain("reviewed local relatedness")
            .And.Contain("automatic destination submission")
            .And.Contain("selection")
            .And.Contain("supplies context, not a lock");
        var commands = pages.CommandGuide();
        commands.Should().Contain("show me the current sessions")
            .And.Contain("collapse conversation")
            .And.Contain("out-of-range positions refuse")
            .And.Contain("Navigation commands do not")
            .And.Contain("disclose the session list to a model");
    }

    [Fact]
    public void SpeechSuggestionGuideExplainsCompleteReviewSeparateConfirmationAndOriginalVoice()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        var settings = pages.SettingsGuide();
        var commands = pages.CommandGuide();
        foreach (var phrase in SpeechSummarySuggestionCommand.FixedPhrases)
        {
            settings.Should().Contain("**" + phrase + "**");
            commands.Should().Contain("**" + phrase + "**");
        }
        settings.Should().Contain("shared device-local").And.Contain("60 seconds")
            .And.Contain("uncertain save is not rollback or success")
            .And.Contain("Voice provenance survives later")
            .And.Contain("Unqualified model execution remains", "the guide must retain qualification boundaries");
    }

    [Theory]
    [InlineData("commands")]
    [InlineData("windows-and-tray")]
    [InlineData("tools-and-built-in-skills")]
    public void EmbeddedGuideDoesNotAdvertiseRetiredUtilities(string pageId)
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, pageId, StringComparison.Ordinal)).Markdown;

        guide.Should().NotContain("calculate <expression>")
            .And.NotContain("calculate help")
            .And.NotContain("what time is it")
            .And.NotContain("help local clock")
            .And.NotContain("host-local-date-and-time")
            .And.NotContain("Validate this snapshot as JSON")
            .And.NotContain("Validate this snapshot as XML");
    }

    [Fact]
    public void Embedded_instructions_guide_explains_find_in_the_shown_file_without_saving()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "instruction-editor", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("## Find in the displayed owned buffer")
            .And.Contain("press Ctrl+F").And.Contain("Shift+F3")
            .And.Contain("exact text, including capital letters, on one line")
            .And.Contain("A result is cleared when the text changes")
            .And.Contain("built-in items you can't edit");
    }

    [Fact]
    public void ConversationGuideRetiresSavedDraftManagementAndExplainsSavingUnsentTextOnClose()
    {
        var commands = new EmbeddedUserDocumentationProvider().GetPages()
            .CommandGuide();
        commands.Should().Contain("Unsent input stays separately for each exact session")
            .And.Contain("no draft Save/Reload/Clear")
            .And.Contain("saves each conversation's unsent text in that session's private storage, without asking")
            .And.Contain("never sends it or replaces text you're writing")
            .And.Contain("asks before closing only when it couldn't save some text")
            .And.NotContain("Recover existing legacy text")
            .And.NotContain("open saved conversation drafts");
    }

    [Fact]
    public void Embedded_instructions_guide_points_metadata_search_to_the_customizations_filter()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "instruction-editor", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("## Search observed owned metadata")
            .And.Contain("**Name, source or disabled state** filter")
            .And.NotContain("Find in selected metadata");
    }

    [Fact]
    public void OwnedRefinementGuideKeepsTheProposalUnsavedUntilSave()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "instruction-editor", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("## Refine the current owned instruction body")
            .And.Contain("`instructions refine`").And.Contain("Review the proposal, then choose **Save**")
            .And.Contain("Nothing is saved until you choose **Save**")
            .And.Contain("saving never runs anything");
    }

    [Fact]
    public void Embedded_response_mode_aliases_explain_exact_future_only_controls_and_refusals()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        var commands = pages.CommandGuide();
        var settings = pages.SettingsGuide();
        foreach (var phrase in new[] { "use visual responses", "use spoken responses", "use spoken and visual responses", "check response mode" })
        {
            commands.Should().Contain("**" + phrase + "**");
            settings.Should().Contain("**" + phrase + "**");
        }
        commands.Should().Contain("future eligible responses only").And.Contain("stale or unconfirmed state refuses")
            .And.Contain("they never answer a pending decision or reach the model");
        settings.Should().Contain("VoiceOnly cannot override call/privacy suppression or speech caps");
    }

    [Fact]
    public void EmbeddedRequestNavigationGuideRetiresWorkPanelWithoutGrantingAuthority()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "windows-and-tray", StringComparison.Ordinal)).Markdown
            .Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\n', ' ');
        guide.Should().Contain("There is no separate Work and attention panel or window.")
            .And.Contain("**Open next conversation**")
            .And.Contain("**Kora, open next request**")
            .And.Contain("Questions and permission requests take priority over finished-reply notices.")
            .And.Contain("Switching preserves each conversation's unsent text and does not answer or approve anything.")
            .And.Contain("**Sessions** opens Chat.")
            .And.Contain("`open all work` to see requests")
            .And.Contain("**Stop all work...** requires a separate review across conversations")
            .And.Contain("without their original admitted target they give guidance rather than running a different search or a model.")
            .And.Contain("Reading work does not select a conversation or allow work to run.")
            .And.Contain("If Kora can't read work, it says so rather than showing an empty list.")
            .And.Contain("complete-record limits, omitted results and page continuation")
            .And.Contain("choose **Search sessions** and type part of a word or phrase from the [title or saved conversation]")
            .And.NotContain("Optional inclusive observed work metadata ranges");
    }

    [Fact]
    public void EmbeddedWorkspaceSearchGuideKeepsOrdinaryDatesAndReceiptStatesWithoutEngineeringPredicates()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        var sessions = pages.Single(page => string.Equals(page.Id, "sessions-window", StringComparison.Ordinal)).Markdown;
        sessions.Should().Contain("submitted-date bounds, observed task state")
            .And.Contain("UTC bounds are inclusive; empty means Any")
            .And.Contain("USER-only with a state yields zero")
            .And.NotContain("generation/revision/sequence/time");
        var windows = pages.Single(page => string.Equals(page.Id, "windows-and-tray", StringComparison.Ordinal)).Markdown;
        windows.Should().Contain("**Find in activity**")
            .And.Contain("**Activity**, **Request state**, **Decision**, **Question state** and **Answer channel**")
            .And.Contain("Finding a recorded decision doesn't approve a new action")
            .And.NotContain("**Search history**")
            .And.NotContain("generation/revision/sequence/time");
        var commands = pages.CommandGuide();
        commands.Should().Contain("inclusive submitted-date bounds and an observed task-state choice with explicit Any")
            .And.Contain("typed/voice syntax is unchanged");
    }

    [Fact]
    public void Embedded_sessions_guide_distinguishes_bounded_native_metadata_from_unadmitted_routing_and_history()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        var windows = pages.Single(page => string.Equals(page.Id, "windows-and-tray", StringComparison.Ordinal)).Markdown;
        windows.Should().Contain("**New session**").And.Contain("**Rename**")
            .And.Contain("120 Unicode scalars / 480 UTF-8 bytes").And.Contain("Duplicate names")
            .And.Contain("metadata revision").And.Contain("no execution task")
            .And.Contain("meaningful activity").And.Contain("**Check selected request**")
            .And.Contain("**Cancel selected request**").And.Contain("A cancellation request doesn't prove the work stopped");
        var commands = pages.CommandGuide();
        commands.Should().Contain("Bounded exact-ID session commands").And.Contain("selected window never redirects")
            .And.Contain("session rename").And.Contain("During protected calls").And.Contain("1,024 UTF-8 bytes")
            .And.Contain("task inspect").And.Contain("task cancel").And.Contain("no effect")
            .And.Contain("previous").And.Contain("before dispatch");
        var privacy = pages.Single(page => string.Equals(page.Id, "privacy-safety-and-logs", StringComparison.Ordinal)).Markdown;
        privacy.Should().Contain("Names never").And.Contain("content digest").And.Contain("never invents titles");
    }

    [Fact]
    public void AccountMemoryGuideSeparatesReplacementReviewSavingAndOneUseConsent()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "profile-memory", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("**This Windows account**").And.Contain("**Review new memory**")
            .And.Contain("**Reject**").And.Contain("**Accept review**, then **Save memory**")
            .And.Contain("removes its old value immediately").And.Contain("**Replace and review**")
            .And.Contain("**Copy to this Windows account...**").And.Contain("**Save and turn on copy**")
            .And.Contain("**Choose memories for a question...**").And.Contain("**1 to 16**")
            .And.Contain("Nothing is preselected").And.Contain("**Review question and selection**")
            .And.Contain("**two minutes**").And.Contain("**Get answer on this device**")
            .And.Contain("without tools or an online fallback");
    }

    [Fact]
    public void Embedded_guide_contains_every_documentation_page_in_navigation_order()
    {
        var provider = new EmbeddedUserDocumentationProvider();

        var first = provider.GetPages();
        var second = provider.GetPages();

        first.Should().BeSameAs(second);
        first.Select(page => page.Id).Should().ContainInOrder(
            "readme",
            "getting-started",
            "voice-and-audio",
            "responses-and-calls",
            "settings",
            "settings-appearance-and-voice",
            "session-permission-levels",
            "commands",
            "commands-records-and-devices",
            "commands-window-tasks",
            "commands-settings-tasks",
            "commands-tasks",
            "tools-and-built-in-skills",
            "customizations",
            "instruction-editor",
            "conversation-instructions",
            "windows-and-tray",
            "sessions-window",
            "data-storage",
            "privacy-safety-and-logs",
            "skill-and-task-execution-design",
            "troubleshooting",
            "folder-answers",
            "mcp-result-follow-up",
            "agent-results",
            "reviewed-context",
            "session-routing",
            "claude-requests",
            "code-highlighting",
            "mcp-transport",
            "conversation-notices",
            "agent-profile-authoring",
            "owned-skill-authoring",
            "markdown-strikethrough",
            "session-dictation",
            "copilot-requests",
            "agent-shared-skill-guidance",
            "independent-agent-runs",
            "evidence-answers",
            "knowledge-sources",
            "profile-memory",
            "external-browser",
            "presence-accessibility",
            "presence-states",
            "diagrams",
            "problem-reports",
            "model-memory-proposals",
            "setting-proposals",
            "screen-capture",
            "waiting-questions",
            "model-session-discovery",
            "session-instructions",
            "hosted-requests");
        AssertInventoryMatchesManifest(first, ReadRawGuideManifest());
        first.Should().OnlyContain(page =>
            !string.IsNullOrWhiteSpace(page.Title)
            && page.Markdown.StartsWith("# ", StringComparison.Ordinal));
        provider.GetStartPage().Should().Be(first[0]);
    }

    [Fact]
    public void RoutingGuideRequiresExactReviewCorrectionAndTruthfulUnqualifiedNewFallback()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "session-routing", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("**Review this destination**").And.Contain("**Correct destination**")
            .And.Contain("Unqualified production providers remain unavailable")
            .And.Contain("physical inference resources are joined")
            .And.Contain("one page of 50").And.Contain("choose **Answer by voice**")
            .And.Contain("Capture must physically close before **Review this destination**")
            .And.MatchRegex(@"choose \*\*Answer by\r?\nvoice\*\* again")
            .And.Contain("No microphone opens automatically at acknowledgment")
            .And.Contain("LocalUi/ActivatedVoice channel")
            .And.Contain("closed and offers native controls")
            .And.Contain("grants, provider state, history, sources and permissions are not moved")
            .And.Contain("separate audited").And.Contain("no automatic fallback after denial");
    }

    [Fact]
    public void Embedded_capability_guide_distinguishes_current_behavior_from_planned_skills()
    {
        var page = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "tools-and-built-in-skills", StringComparison.Ordinal));

        page.Title.Should().Be("Tools and built-in skills");
        page.Markdown.Should().Contain("[check PowerShell setup](#powershell-for-built-in-skills)")
            .And.Contain("[ask to lock Windows](commands-tasks.md#lock-windows) or a model suggests it, the same script review and permission apply.")
            .And.Contain("Permission for an action named Lock isn't enough.")
            .And.Contain("If you asked by voice, the same call restrictions still apply.");
        page.Markdown.Should().Contain("### Lock the machine");
        page.Markdown.Should().Contain("### Shut down the computer");
        page.Markdown.Should().Contain("### Restart the computer");
        page.Markdown.Should().Contain("### Read-only integration skill");
        page.Markdown.Should().Contain("Kora doesn't include a skill for reading GitHub, Azure DevOps or deployment data.")
            .And.Contain("[MCP availability](mcp-transport.md#availability)");
        page.Markdown.Should().Contain("## 14. Persistent sessions, history, and shared questions");
        page.Markdown.Should().Contain("## 15. Deferred context, knowledge, and general execution");
        page.Markdown.Should().Contain("General concurrent workers/provider scheduling remain unqualified");
        page.Markdown.Should().Contain("retain")
            .And.Contain("applicable grants and selected policy during calls")
            .And.Contain("Off");
    }

    [Fact]
    public void EmbeddedCapabilityGuideRequiresPreparedContainedRuntimeAndIndependentActionAdmission()
    {
        var markdown = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "tools-and-built-in-skills", StringComparison.Ordinal)).Markdown;
        var skills = markdown.Split("## 13. Built-in skills", StringSplitOptions.None)[1]
            .Split("## 14. Persistent sessions, history, and shared questions", StringSplitOptions.None)[0];

        skills.Should().Contain("the protected copy of PowerShell must be **Prepared**")
            .And.Contain("Kora must be able to block access to your files and network.")
            .And.Contain("If the copy is missing, changed or not prepared, Kora won't use another way to run the skill.")
            .And.Contain("Review the skill description, script and every helper file.")
            .And.Contain("Permission applies only to those files. If any change, review them again.")
            .And.Contain("Choosing a model or turning on listening doesn't approve a skill.")
            .And.Contain("not arbitrary scripts or shell commands")
            .And.Contain("Preparation doesn't approve a skill or confirm a shutdown or restart.")
            .And.NotContain("Development Preview")
            .And.NotContain("Set up development preview capabilities");
        skills.Should().Contain("Without permission for the script and separate confirmation, Kora won't ask Windows to shut down.")
            .And.Contain("Kora won't ask Windows to restart without both approvals.")
            .And.Contain("confirm separately within 30 seconds using the same method you used to ask")
            .And.Contain("Restart needs [its own script permission and confirmation");
        skills.Should().Contain("### Scripts and their permissions")
            .And.MatchRegex(@"\*\*Never\*\*, \*\*Allow once\*\*, \*\*Allow in this session\*\* or\s+\*\*Always allow\*\*")
            .And.Contain("**Cancel run** stops the script.")
            .And.Contain("runs with your normal Windows")
            .And.Contain("removing one means Kora asks again next time")
            .And.Contain("Scripts can't use files or folders yet.");
        skills.Should().Contain("[Scripts a model writes](#scripts-and-their-permissions) have separate permissions.")
            .And.Contain("**Approve all** never skips a model-written");
        markdown.Should().Contain("Ollama, Claude and signed-in Copilot conversations can request the page when the tool and its review are available.")
            .And.Contain("[Separate Copilot requests](copilot-requests.md#hosted-sends-are-automatic) don't use tools.")
            .And.Contain("With **Approve all**, Kora can fetch the page and share its text without asking.");
    }

    [Fact]
    public void McpFollowUpGuideStatesAvailabilityAndWarnsWhenReviewCanSendWithoutConfirmation()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "mcp-result-follow-up", StringComparison.Ordinal));

        guide.Title.Should().Be("Ask about an MCP tool result");
        guide.Markdown.Should().Contain("**Answering is unavailable in this build.**")
            .And.Contain("Kora doesn't have any external MCP tools it can verify as read-only for this feature.")
            .And.Contain("[Checking access or signing in](mcp-transport.md#availability) doesn't change which tools Kora can verify.")
            .And.Contain("uses that result without calling the tool again.")
            .And.Contain("in its original **Active** conversation qualifies.")
            .And.Contain("**With Approve all, choosing Review complete observation and question can send an eligible request to the on-device model immediately.**")
            .And.Contain("**Consent to ONE local-only tool-free answer**")
            .And.Contain("Permission to call the tool isn't permission to share its result with a model.")
            .And.Contain("it won't send a partial request or switch to an online model.")
            .And.Contain("can't undo processing or take back data already sent.")
            .And.Contain("Kora won't automatically retry, and cancelling doesn't clear an unconfirmed request.");
    }

    [Fact]
    public void DiagramGuideExplainsExplicitLocalRenderingLimitsAndOriginalTextAccess()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "diagrams", StringComparison.Ordinal));

        guide.Title.Should().Be("Read diagrams");
        guide.Markdown.Should().Contain("on this PC without downloading anything or sending the diagram to a website.")
            .And.Contain("**Render selected Mermaid diagram**")
            .And.Contain("Opening the answer or selecting a diagram doesn't draw it.")
            .And.Contain("**Cancel diagram**")
            .And.Contain("more than eight such blocks, Kora doesn't offer any of them.")
            .And.Contain("256 KiB of UTF-8 text")
            .And.Contain("32 KiB of UTF-8 text, 500 nodes and 1,000 connections.")
            .And.Contain("more than two seconds to draw")
            .And.Contain("the original text instead of a partial diagram")
            .And.Contain("**Original text** (Ctrl+U)")
            .And.Contain("Drawing a diagram doesn't enable copying from a saved conversation.");
    }

    [Fact]
    public void EmbeddedVoiceGuideRequiresVerifiedKoraAssetsAndListeningConsentWithoutAcousticQualification()
    {
        var markdown = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "voice-and-audio", StringComparison.Ordinal)).Markdown;
        markdown = Regex.Replace(markdown, @"\s+", " ", RegexOptions.None, TimeSpan.FromSeconds(1));

        markdown.Should().Contain("Beside **Microphone** in **Settings > Speech & audio**")
            .And.Contain("**Allow listening on this device**, then turn on **Listen for \"Kora\"**")
            .And.Contain("after the setup disclosure and consent")
            .And.Contain("when permission and the current microphone, name and app checks pass")
            .And.Contain("Permission alone does not start automatic listening.")
            .And.Contain("Each time Kora starts with the setting on, it checks the speech data first.")
            .And.Contain("Automatic capture waits for that check.")
            .And.Contain("the saved choice stays selected but the microphone does not open")
            .And.Contain("Saying the name is not permission.")
            .And.Contain("each answer or approval needs a new activation")
            .And.Contain("Wake accuracy hasn't been measured.")
            .And.NotContain("Development Preview")
            .And.NotContain("No production names are qualified");
    }

    [Fact]
    public void Embedded_command_guide_lists_every_task_and_its_exact_variants()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages().CommandGuide();
        var commands = new BuiltInCommandCatalog().GetCommands();
        var sections = Regex.Split(
                guide,
                "^### ",
                RegexOptions.Multiline,
                TimeSpan.FromSeconds(1))
            .Skip(1)
            .ToArray();

        sections.Should().HaveCount(commands.Count + 31);
        var surfaces = sections.Single(section => section.StartsWith(
            "Show or hide just the dots or the window", StringComparison.Ordinal));
        foreach (var phrase in Kora.Core.Commands.SurfaceVisibilityCommand.FixedPhrases)
        { surfaces.Should().Contain("**" + phrase + "**"); }
        var sessionModelSuggestion = sections.Single(section => section.StartsWith(
            "Review a model's suggestion for this session", StringComparison.Ordinal));
        sessionModelSuggestion.Should().Contain("`Review model suggestion`")
            .And.Contain("`confirm model change` / `cancel model change`")
            .And.Contain("it can't change anything").And.Contain("one suggestion per session for up to five minutes")
            .And.Contain("Reviewing uses the suggestion up").And.Contain("changes nothing");
        var checkIn = sections.Single(section => section.StartsWith("Answer a running-turn check-in", StringComparison.Ordinal));
        foreach (var phrase in Kora.Core.Commands.TurnCheckInReply.FixedPhrases) { checkIn.Should().Contain("**" + phrase + "**"); }
        checkIn.Should().Contain("**keep going for 10 minutes** (whole minutes 1-60)")
            .And.Contain("assistant-name prefix").And.Contain("every turn keeps running");
        var timeoutSuggestion = sections.Single(section => section.StartsWith(
            "Review one retained response-timeout suggestion", StringComparison.Ordinal));
        foreach (var phrase in Kora.Application.Configuration.RegisteredSettings.RegisteredSettingSuggestionCommand.ResponseTimeoutPhrases)
        { timeoutSuggestion.Should().Contain("`" + phrase + "`"); }
        timeoutSuggestion.Should().Contain("not provider deadlines").And.Contain("Review saves nothing")
            .And.Contain("Activated voice requires the current assistant-name prefix");
        var detailPresentation = sections.Single(section => section.StartsWith(
            "Detail presentation preference", StringComparison.Ordinal));
        foreach (var phrase in Kora.Application.Configuration.DetailPresentationCommand.FixedPhrases)
        { detailPresentation.Should().Contain(phrase); }
        detailPresentation.Should().Contain("confirmation is separate")
            .And.Contain("future publications").And.Contain("never saves a preference")
            .And.Contain("no new question").And.Contain("automatic opening");
        var namedOpening = sections.Single(section => section.StartsWith(
            "Open a conversation by its readable name", StringComparison.Ordinal));
        namedOpening.Should().Contain("open conversation \"Exact readable name\"")
            .And.Contain("read conversation \"Exact readable name\"")
            .And.Contain("Nothing is selected by default")
            .And.Contain("Open this exact").And.Contain("real retained history")
            .And.Contain("unsent input is kept unchanged").And.Contain("60 seconds")
            .And.Contain("late confirmation cannot substitute")
            .And.Contain("never creates New");
        var namedInvocation = sections.Single(section => section.StartsWith(
            "Invoke an instruction-only skill by readable name", StringComparison.Ordinal));
        namedInvocation.Should().Contain("use skill <exact declared readable name>")
            .And.Contain("skill choice <displayed number>").And.Contain("skill close")
            .And.Contain("read consent").And.Contain("No row is selected automatically")
            .And.Contain("replacement inspection cannot retarget queued input")
            .And.Contain("unchanged original user task").And.Contain("Confirm exact invocation once")
            .And.Contain("original typed/voice channel survives").And.Contain("cancels and joins actual work");
        var volumeSuggestion = sections.Single(section => section.StartsWith(
            "Review one retained assistant Kora volume suggestion", StringComparison.Ordinal));
        foreach (var phrase in PlaybackVolumeSuggestionCommand.FixedPhrases)
        { volumeSuggestion.Should().Contain("**" + phrase + "**"); }
        volumeSuggestion.Should().Contain("Review is inert").And.Contain("60 seconds").And.Contain("Original voice");
        sections.Single(section => section.StartsWith("Reviewed one-tool shared skill invocation", StringComparison.Ordinal))
            .Should().Contain("tool skill review tool revision").And.Contain("tool skill confirm invocation")
            .And.Contain("exact-destination permission grant").And.Contain("This session/Always grant is reused")
            .And.Contain("unqualified local model remains explicitly unavailable");
        var speechSuggestion = sections.Single(section => section.StartsWith(
            "Review one retained assistant speech limit suggestion", StringComparison.Ordinal));
        foreach (var phrase in SpeechSummarySuggestionCommand.FixedPhrases)
        { speechSuggestion.Should().Contain("**" + phrase + "**"); }
        speechSuggestion.Should().Contain("separate fresh input").And.Contain("original voice classification")
            .And.Contain("never the newest message").And.Contain("shared audited settings service");
        var disposition = sections.Single(section => section.StartsWith("Review one exact session's logical disposition", StringComparison.Ordinal));
        disposition.Should().Contain(SessionDispositionReviewCommand.Syntax)
            .And.Contain("Review removes nothing").And.Contain("already-open preview")
            .And.Contain(SessionDispositionReviewCommand.ConfirmSyntax)
            .And.Contain(SessionDispositionReviewCommand.ConfirmStopAndDeleteSyntax)
            .And.Contain("every inventory count").And.Contain("Forbidden or interrupted readback refuses")
            .And.Contain("Protected calls refuse").And.Contain("single-use")
            .And.Contain("actual input channel").And.Contain("joins actual owned resources")
            .And.Contain("never saves").And.Contain("current");
        var answerReview = sections.Single(section => section.StartsWith("Mark one retained answer reviewed", StringComparison.Ordinal));
        foreach (var phrase in AnswerReviewVoiceCommand.FixedPhrases) { answerReview.Should().Contain("`" + phrase + "`"); }
        answerReview.Should().Contain("current canonical Details").And.Contain("conversation name and answer sequence")
            .And.Contain("Forbidden speech, protected calls").And.Contain("lost original-input admission")
            .And.Contain("ActivatedVoice").And.Contain("No missing answer, newer result or other conversation is substituted")
            .And.Contain("not a read receipt").And.Contain("Read again");
        var conversationSearch = sections.Single(section => section.StartsWith("Search one explicitly addressed retained conversation", StringComparison.Ordinal));
        conversationSearch.Should().Contain("conversation search <session-id> -- <verbatim query>")
            .And.Contain("conversation search next <session-id>")
            .And.Contain("conversation search cancel <session-id>")
            .And.Contain("current assistant-name prefix")
            .And.Contain("not a caller-supplied cursor or JSON")
            .And.Contain("unsent buffers")
            .And.Contain("visual-only")
            .And.Contain("same")
            .And.Contain("canonical search service");
        var responseWindow = sections.Single(section => section.StartsWith(
            "Inspect or change Kora's response-window visibility preferences", StringComparison.Ordinal));
        var responseWindowPhrases = Regex.Matches(responseWindow[..responseWindow.IndexOf("These are complete", StringComparison.Ordinal)],
            @"\*\*(?<phrase>[^*]+)\*\*", RegexOptions.None, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["phrase"].Value).ToArray();
        responseWindowPhrases.Should().HaveCount(26).And.OnlyContain(phrase =>
            ResponseWindowCommand.Parse(phrase, "Kora") != null
            && ResponseWindowCommand.Parse(phrase, "Kora")!.Operation != AppearanceCommandOperation.Clarify);
        responseWindowPhrases.Where(phrase => ResponseWindowCommand.Parse(phrase, "Kora")!.TopmostMode != null)
            .Select(phrase => ResponseWindowCommand.Parse(phrase, "Kora")!.TopmostMode)
            .Should().BeEquivalentTo(Enum.GetValues<ResponseWindowTopmostMode>());
        responseWindowPhrases.Where(phrase => ResponseWindowCommand.Parse(phrase, "Kora")!.EscapeHides != null)
            .Select(phrase => ResponseWindowCommand.Parse(phrase, "Kora")!.EscapeHides)
            .Should().BeEquivalentTo(Enum.GetValues<EscapeHidesKoraMode>());
        responseWindow.Should().Contain("No automatic rewrite").And.Contain("pending question/approval")
            .And.Contain("AlwaysShow=false").And.Contain("Topmost=CompactOnly");
        var attachment = sections.Single(section => section.StartsWith("Inspect one retained attachment by exact session address", StringComparison.Ordinal));
        attachment.Should().Contain("session attachment inspect <session-id>").And.Contain("inspection-only")
            .And.Contain("never answers a pending question");
        var editor = sections.Single(section => section.StartsWith("Edit an owned instruction or literal prompt without a model", StringComparison.Ordinal));
        editor.Should().Contain("open Customizations on the right type").And.Contain("**Check for problems**")
            .And.Contain("nothing is saved without your confirmation")
            .And.Contain("there is no separate command to turn on use").And.NotContain("`activate`");
        sections.Should().Contain(section => section.StartsWith("Explicitly select a saved revision", StringComparison.Ordinal));
        var webPage = sections.Single(section => section.StartsWith(
            "Retrieve an explicit web page", StringComparison.Ordinal));
        webPage.Should().Contain("get web page https://example.com/page")
            .And.Contain("public-network")
            .And.Contain("network.get_web_page")
            .And.Contain("current-turn use")
            .And.Contain("LocalOnly text");
        var sharedSkills = sections.Single(section => section.StartsWith("Inspect shared profile skills locally", StringComparison.Ordinal));
        sharedSkills.Should().Contain("immutable").And.Contain("inspection alone grant no invocation")
            .And.Contain("unavailable").And.Contain("removed/replaced/busy sources fail closed");
        var sharedInvocation = sections.Single(section => section.StartsWith("Reviewed instruction-only shared skill invocation", StringComparison.Ordinal));
        sharedInvocation.Should().Contain("shared skill enable").And.Contain("shared skill confirm invocation")
            .And.Contain("unchanged original request").And.Contain("two minutes")
            .And.Contain("all tools and hosted fallback are denied").And.Contain("existing Active conversation");
        var skillSearch = sections.Single(section => section.StartsWith("Search admitted skill package metadata", StringComparison.Ordinal));
        skillSearch.Should().Contain("ordinal-ignore-case").And.Contain("256 UTF-16 units / 512 strict UTF-8 bytes")
            .And.Contain("In **Customizations > Skills**, type in the filter").And.Contain("at most 32 snapshots")
            .And.Contain("All / Instruction-compatible / Instruction-incompatible")
            .And.Contain("requires explicit result selection").And.Contain("no model/tool/typed/voice search route");
        var sessions = sections.Single(section => section.StartsWith(
            "Inspect existing minimal durable sessions", StringComparison.Ordinal));
        var sessionPhrases = Regex.Matches(sessions, @"^- \*\*(?<phrase>.+?)\*\*\r?$",
            RegexOptions.Multiline, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["phrase"].Value).ToArray();
        sessionPhrases.Should().Equal("open sessions");
        sections.Should().NotContain(section => section.Contains("open new request", StringComparison.OrdinalIgnoreCase));
        var appearance = sections.Single(section => section.StartsWith(
            "Inspect or change an admitted appearance option", StringComparison.Ordinal));
        var appearancePhrases = Regex.Matches(appearance, @"^- \*\*(?<phrase>.+?)\*\*\r?$",
            RegexOptions.Multiline, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["phrase"].Value).ToArray();
        appearancePhrases.Should().Equal("list appearance settings", "get settings.appearance.theme-and-reading.theme",
            "status settings.appearance.theme-and-reading.reader-text-scale", "set settings.appearance.theme-and-reading.reader-text-scale to 200",
            "set settings.appearance.theme-and-reading.theme to dark", "reset settings.appearance.theme-and-reading.theme");
        appearancePhrases.Should().OnlyContain(phrase => AppearanceCommand.Parse(phrase, "Kora") != null);
        var naturalAppearance = sections.Single(section => section.StartsWith(
            "Natural exact app theme and native reader text scale", StringComparison.Ordinal));
        var naturalPhrases = Regex.Matches(naturalAppearance, @"^- \*\*(?<phrase>.+?)\*\*\r?$",
            RegexOptions.Multiline, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["phrase"].Value).ToArray();
        naturalPhrases.Should().Equal("use dark mode", "use light mode", "use system theme",
            "use reduced motion", "follow system motion",
            "get reader text scale", "status reader text scale", "reset reader text scale",
            "set reader text scale to `<integer>` percent",
            "increase reader text scale by `<positive integer>` percentage points",
            "decrease reader text scale by `<positive integer>` percentage points");
        foreach (var phrase in naturalPhrases)
        {
            var example = phrase.Replace("`<integer>`", "125", StringComparison.Ordinal)
                .Replace("`<positive integer>`", "25", StringComparison.Ordinal);
            NaturalAppearanceCommand.Parse(example, "Kora")!.Operation.Should().NotBe(AppearanceCommandOperation.Clarify);
        }
        naturalAppearance.Should().Contain("current configured assistant-name prefix")
            .And.Contain("fresh confirmed state").And.Contain("percentage points")
            .And.Contain("revision-bound proposal").And.Contain("no OS/global UI scale");
        var output = sections.Single(section => section.StartsWith(
            "Inspect or change an exact output choice", StringComparison.Ordinal));
        var outputPhrases = Regex.Matches(output, @"^- \*\*(?<phrase>.+?)\*\*\r?$",
            RegexOptions.Multiline, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["phrase"].Value).ToArray();
        outputPhrases.Should().Equal("list output settings", "get settings.speech-audio.output.device", "status settings.speech-audio.output.device",
            "set settings.speech-audio.output.device to `<exact presented endpoint ID>`", "reset settings.speech-audio.output.device");
        outputPhrases.Should().OnlyContain(phrase => OutputDeviceCommand.Parse(phrase, "Kora") != null);
        var volume = sections.Single(section => section.StartsWith(
            "Inspect or change Kora playback volume", StringComparison.Ordinal));
        var volumePhrases = Regex.Matches(volume, @"^- \*\*(?<phrase>.+?)\*\*\r?$",
            RegexOptions.Multiline, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["phrase"].Value).ToArray();
        volumePhrases.Should().Equal("list volume settings", "get settings.speech-audio.output.playback-volume", "status settings.speech-audio.output.playback-volume",
            "set settings.speech-audio.output.playback-volume to 30", "reset settings.speech-audio.output.playback-volume", "speak louder", "speak quieter");
        volumePhrases.Should().OnlyContain(phrase => PlaybackVolumeCommand.Parse(phrase, "Kora") != null);
        var rate = sections.Single(section => section.StartsWith(
            "Inspect or change Windows-native speech rate", StringComparison.Ordinal));
        var ratePhrases = Regex.Matches(rate, @"^- \*\*(?<phrase>.+?)\*\*\r?$",
            RegexOptions.Multiline, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["phrase"].Value).ToArray();
        ratePhrases.Should().Equal("list rate settings", "get settings.speech-audio.output.windows-rate", "status settings.speech-audio.output.windows-rate",
            "set settings.speech-audio.output.windows-rate to -10", "set settings.speech-audio.output.windows-rate to 0", "set settings.speech-audio.output.windows-rate to 10", "reset settings.speech-audio.output.windows-rate",
            "speak faster", "speak slower");
        ratePhrases.Should().OnlyContain(phrase => WindowsSpeechRateCommand.Parse(phrase, "Kora") != null);
        rate.Should().Contain("Kokoro is unsupported and unchanged").And.Contain("default/reset **0**");
        var responseMode = sections.Single(section => section.StartsWith(
            "Inspect or change the device-default response mode", StringComparison.Ordinal));
        var responseModePhrases = Regex.Matches(responseMode, @"^- \*\*(?<phrase>.+?)\*\*\r?$",
            RegexOptions.Multiline, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["phrase"].Value).ToArray();
        responseModePhrases.Should().Equal("list response settings", "get settings.responses.output.default-mode", "status settings.responses.output.default-mode",
            "set settings.responses.output.default-mode to Hybrid", "set settings.responses.output.default-mode to VoiceOnly",
            "set settings.responses.output.default-mode to VisualOnly", "reset settings.responses.output.default-mode");
        responseModePhrases.Should().OnlyContain(phrase => ResponseModeCommand.Parse(phrase, "Kora") != null);
        var speech = sections.Single(section => section.StartsWith(
            "Inspect or change an installed speech choice", StringComparison.Ordinal));
        var speechPhrases = Regex.Matches(speech, @"^- \*\*(?<phrase>.+?)\*\*\r?$",
            RegexOptions.Multiline, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["phrase"].Value).ToArray();
        speechPhrases.Should().Equal("list speech settings", "get settings.speech-audio.setup.provider", "get settings.speech-audio.output.voice",
            "set settings.speech-audio.setup.provider to windows-sapi", "set settings.speech-audio.output.voice to kokoro / af_heart",
            "reset settings.speech-audio.setup.provider", "reset settings.speech-audio.output.voice");
        speechPhrases.Should().OnlyContain(phrase => SpeechCommand.Parse(phrase, "Kora") != null);
        var summaries = sections.Single(section => section.StartsWith(
            "Inspect or lower spoken summary caps", StringComparison.Ordinal));
        var summaryPhrases = Regex.Matches(summaries, @"^- \*\*(?<phrase>.+?)\*\*\r?$",
            RegexOptions.Multiline, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["phrase"].Value).ToArray();
        summaryPhrases.Should().Equal("show spoken summary limits", "set spoken summary sentence limit to 2",
            "set spoken summary word limit to 40", "reset spoken summary sentence limit", "reset spoken summary word limit",
            "list speech settings", "get settings.speech-audio.output.summary-sentences", "get settings.speech-audio.output.summary-words",
            "set settings.speech-audio.output.summary-sentences to 2", "set settings.speech-audio.output.summary-words to 40",
            "reset settings.speech-audio.output.summary-sentences", "reset settings.speech-audio.output.summary-words");
        summaryPhrases.Should().OnlyContain(phrase => SpeechCommand.Parse(phrase, "Kora") != null);
        var settings = new EmbeddedUserDocumentationProvider().GetPages().SettingsGuide();
        foreach (var descriptor in AppearanceOptionRegistry.Options)
            settings.Should().Contain(descriptor.Id);
        foreach (var descriptor in SpeechOptionRegistry.Options)
            settings.Should().Contain(descriptor.Id);
        var sessionCommands = sections.Single(section => section.StartsWith("Bounded exact-ID session commands", StringComparison.Ordinal));
        sessionCommands.Should().Contain("session help").And.Contain("session list").And.Contain("session status")
            .And.Contain("session inspect").And.Contain("session create").And.Contain("session rename")
            .And.Contain("session done").And.Contain("session resume");
        sections = sections.Where(section => !ReferenceEquals(section, appearance)
            && !ReferenceEquals(section, detailPresentation)
            && !ReferenceEquals(section, naturalAppearance)
            && !ReferenceEquals(section, disposition)
            && !ReferenceEquals(section, answerReview)
            && !ReferenceEquals(section, responseWindow)
            && !ReferenceEquals(section, output)
            && !ReferenceEquals(section, volume)
            && !ReferenceEquals(section, rate)
            && !ReferenceEquals(section, responseMode)
            && !ReferenceEquals(section, sessions) && !ReferenceEquals(section, speech)
            && !ReferenceEquals(section, sessionCommands) && !ReferenceEquals(section, summaries)).ToArray();
        sections = sections.Where(section => !ReferenceEquals(section, sharedSkills)
            && !ReferenceEquals(section, timeoutSuggestion)
            && !ReferenceEquals(section, namedOpening)
            && !ReferenceEquals(section, sessionModelSuggestion)
            && !ReferenceEquals(section, speechSuggestion)
            && !ReferenceEquals(section, volumeSuggestion)
            && !ReferenceEquals(section, sharedInvocation)
            && !ReferenceEquals(section, webPage) && !ReferenceEquals(section, conversationSearch)
            && !ReferenceEquals(section, attachment)
            && !ReferenceEquals(section, checkIn)
            && !ReferenceEquals(section, surfaces)).ToArray();
        for (var index = 0; index < commands.Count; index++)
        {
            var phrases = Regex.Matches(
                    sections[index],
                    @"^- \*\*(?<phrase>.+?)\*\*\r?$",
                    RegexOptions.Multiline,
                    TimeSpan.FromSeconds(1))
                .Select(match => match.Groups["phrase"].Value.ToLowerInvariant());

            phrases.Should().Equal(
                commands[index].AllPhrases.Select(phrase => phrase.ToLowerInvariant()),
                because: $"the {commands[index].Action} task must document all of its variants in catalog order");
        }
    }

    [Fact]
    public void Embedded_details_guide_names_actual_entry_limits_copy_and_pending_history_gates()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        var windows = pages.Single(page => string.Equals(page.Id, "windows-and-tray", StringComparison.Ordinal));
        windows.Markdown.Should().Contain("**Search help pages**").And.Contain("**Clear documentation search**")
            .And.Contain("best matching section").And.Contain("title-only match")
            .And.NotContain("**Open details**");
        windows.Markdown.Should().Contain("**256 KiB UTF-8**");
        windows.Markdown.Should().Contain("**512 blocks**");
        windows.Markdown.Should().Contain("**4,096 nodes**");
        windows.Markdown.Should().Contain("**32 nesting levels**");
        windows.Markdown.Should().Contain("**8 open viewers**");
        windows.Markdown.Should().Contain("**Copy exact source**");
        windows.Markdown.Should().Contain("not durable conversation history");
        windows.Markdown.Should().Contain("Privacy closure clears and closes details");
        windows.Markdown.Should().Contain("assistive-technology trials remain pending");
        var responses = pages.Single(page => string.Equals(page.Id, "responses-and-calls", StringComparison.Ordinal));
        responses.Markdown.Should().Contain("**Full answer**").And.Contain("**Details**")
            .And.Contain("can't open the reader or move keyboard focus")
            .And.NotContain("Documentation for an exact embedded page");
        responses.Markdown.Should().Contain("default **5 seconds**");
    }

    [Fact]
    public void Unknown_pages_follow_known_pages_in_title_order()
    {
        var provider = CreateProvider(
            ("Kora.Docs.zeta.md", "# Alpha custom"),
            ("Kora.Docs.settings.md", "# Settings"),
            ("Kora.Docs.readme.md", "# Start"),
            ("Kora.Docs.alpha.md", "# Zulu custom"),
            ("Kora.Other.ignore.md", "# Ignore"));

        var pages = provider.GetPages();

        pages.Select(page => page.Id).Should().Equal(
            "readme",
            "settings",
            "zeta",
            "alpha");
    }

    [Fact]
    public void Inventory_oracle_preserves_preferred_order_title_sort_and_manifest_order_for_title_ties()
    {
        UserDocumentationPage[] manifest =
        [
            new("zeta", "Alpha custom", "# Alpha custom"),
            new("settings", "A settings", "# A settings"),
            new("readme", "Z start", "# Z start"),
            new("second", "Same title", "# Same title"),
            new("first", "same title", "# same title"),
            new("alpha", "Zulu custom", "# Zulu custom"),
        ];
        var provider = CreateProvider(manifest
            .Select(page => ($"Kora.Docs.{page.Id}.md", page.Markdown)).ToArray());
        var pages = provider.GetPages();

        pages.Select(page => page.Id).Should().Equal(
            "readme", "settings", "zeta", "second", "first", "alpha");
        AssertInventoryMatchesManifest(pages, manifest);
    }

    [Theory]
    [InlineData("omitted")]
    [InlineData("extra")]
    [InlineData("duplicated")]
    [InlineData("misordered")]
    [InlineData("wrong-title")]
    [InlineData("wrong-content")]
    public void Inventory_oracle_rejects_catalogues_that_differ_from_the_raw_manifest(string mutation)
    {
        UserDocumentationPage[] manifest =
        [
            new("settings", "Settings", "# Settings"),
            new("readme", "Start", "# Start"),
            new("new-guide", "Additional guide", "# Additional guide"),
        ];
        List<UserDocumentationPage> catalogue = [manifest[1], manifest[0], manifest[2]];
        switch (mutation)
        {
            case "omitted":
                catalogue.RemoveAt(2);
                break;
            case "extra":
                catalogue.Add(new("unexpected", "Unexpected", "# Unexpected"));
                break;
            case "duplicated":
                catalogue.Add(catalogue[2]);
                break;
            case "misordered":
                (catalogue[0], catalogue[1]) = (catalogue[1], catalogue[0]);
                break;
            case "wrong-title":
                catalogue[2] = catalogue[2] with { Title = "Wrong title" };
                break;
            case "wrong-content":
                catalogue[2] = catalogue[2] with { Markdown = "# Additional guide\nChanged" };
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mutation));
        }

        using var scope = new AssertionScope();
        AssertInventoryMatchesManifest(catalogue, manifest);
        scope.Discard().Should().NotBeEmpty();
    }

    [Fact]
    public void Missing_documentation_resources_are_rejected()
    {
        var provider = CreateProvider(("Kora.Other.ignore.md", "# Ignore"));

        var action = provider.GetPages;

        action.Should().Throw<InvalidOperationException>()
            .WithMessage("*No embedded Kora documentation*");
    }

    [Fact]
    public void Missing_start_page_is_rejected()
    {
        var provider = CreateProvider(("Kora.Docs.settings.md", "# Settings"));

        var action = provider.GetStartPage;

        action.Should().Throw<InvalidOperationException>()
            .WithMessage("*start page*");
    }

    [Fact]
    public void Missing_resource_stream_is_rejected()
    {
        var provider = new EmbeddedUserDocumentationProvider(
            () => ["Kora.Docs.readme.md"],
            _ => null);

        var action = provider.GetPages;

        action.Should().Throw<InvalidOperationException>()
            .WithMessage("*resource*unavailable*");
    }

    [Theory]
    [InlineData("No heading")]
    [InlineData("#   ")]
    public void Page_without_a_level_one_heading_is_rejected(string markdown)
    {
        var provider = CreateProvider(("Kora.Docs.readme.md", markdown));

        var action = provider.GetPages;

        action.Should().Throw<InvalidDataException>()
            .WithMessage("*no level-one heading*");
    }

    [Fact]
    public void Bundled_presence_images_have_light_theme_variants_and_are_cached()
    {
        var provider = new EmbeddedUserDocumentationProvider();

        var images = provider.GetImages();

        images.Keys.Should().BeEquivalentTo(PresenceStates.Select(state => $"images/presence-{state}.png"));
        foreach (var image in images.Values)
        {
            (image.PixelWidth, image.PixelHeight).Should().Be((400, 400));
            image.LightThemePng.HasValue.Should().BeTrue();
            image.Png.ToArray().Should().NotEqual(image.LightThemePng!.Value.ToArray());
        }
        provider.GetImages().Should().BeSameAs(images);
        provider.GetPages().Should().NotContain(page => page.Id.StartsWith("images", StringComparison.Ordinal));
    }

    [Fact]
    public void Provider_without_an_image_catalogue_exposes_no_images() =>
        ((IUserDocumentationProvider)new PagesOnlyProvider()).GetImages().Should().BeEmpty();

    [Fact]
    public void Image_catalogue_keys_exact_relative_references_and_pairs_optional_light_variants()
    {
        var dark = Png(4, 2);
        var light = Png(4, 2, fill: 7);
        var plain = Png(1, 1);
        var provider = CreateImageProvider(
            ("Kora.Docs.images.state-one.png", dark),
            ("Kora.Docs.images.state-one.light.png", light),
            ("Kora.Docs.images.plain.png", plain),
            ("Kora.Docs.readme.md", "# Readme"u8.ToArray()));

        var images = provider.GetImages();

        images.Keys.Should().BeEquivalentTo("images/state-one.png", "images/plain.png");
        var paired = images["images/state-one.png"];
        paired.Reference.Should().Be("images/state-one.png");
        (paired.PixelWidth, paired.PixelHeight).Should().Be((4, 2));
        paired.Png.ToArray().Should().Equal(dark);
        paired.LightThemePng!.Value.ToArray().Should().Equal(light);
        images["images/plain.png"].LightThemePng.HasValue.Should().BeFalse();
        images.Should().NotContainKey("images/STATE-ONE.png");
    }

    [Theory]
    [InlineData("Kora.Docs.images.Bad_Name.png", "*lowercase hyphenated .png*")]
    [InlineData("Kora.Docs.images.state.gif", "*lowercase hyphenated .png*")]
    [InlineData("Kora.Docs.images.png", "*lowercase hyphenated .png*")]
    [InlineData("Kora.Docs.images.light.png", "*lowercase hyphenated .png*")]
    [InlineData("Kora.Docs.images.-state.png", "*lowercase hyphenated .png*")]
    [InlineData("Kora.Docs.images.orphan.light.png", "*no default-theme image*")]
    public void Invalid_image_resource_names_are_rejected(string name, string message)
    {
        var provider = CreateImageProvider((name, Png(1, 1)));

        var action = provider.GetImages;

        action.Should().Throw<InvalidDataException>().WithMessage(message);
    }

    [Fact]
    public void Missing_image_stream_is_rejected()
    {
        var provider = new EmbeddedUserDocumentationProvider(() => ["Kora.Docs.images.state.png"], _ => null);

        var action = provider.GetImages;

        action.Should().Throw<InvalidOperationException>().WithMessage("*resource*unavailable*");
    }

    [Fact]
    public void Oversized_image_stream_is_rejected_without_reading_past_the_bound()
    {
        var oversized = new byte[UserDocumentationImage.MaximumBytes + 1];
        var provider = CreateImageProvider(("Kora.Docs.images.state.png", oversized));

        var action = provider.GetImages;

        action.Should().Throw<InvalidDataException>().WithMessage("*exceeds 256 KiB*");
    }

    [Theory]
    [InlineData(4, 3)]
    [InlineData(3, 4)]
    public void Light_variant_with_different_dimensions_is_rejected(int width, int height)
    {
        var provider = CreateImageProvider(
            ("Kora.Docs.images.state.png", Png(4, 4)),
            ("Kora.Docs.images.state.light.png", Png(width, height)));

        var action = provider.GetImages;

        action.Should().Throw<InvalidDataException>().WithMessage("*different dimensions*");
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(1025, 1)]
    [InlineData(1, 1025)]
    public void Image_dimensions_outside_the_bound_are_rejected(int width, int height)
    {
        var action = () => new UserDocumentationImage("images/state.png", Png(width, height), null);

        action.Should().Throw<InvalidDataException>().WithMessage("*1 to 1024 pixels*");
    }

    [Fact]
    public void Image_dimensions_at_the_bound_are_admitted()
    {
        var image = new UserDocumentationImage("images/state.png", Png(1024, 1024), null);

        (image.PixelWidth, image.PixelHeight).Should().Be((1024, 1024));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Non_png_image_bytes_are_rejected(int corruption)
    {
        var bytes = Png(1, 1);
        switch (corruption)
        {
            case 0: bytes[1] = (byte)'J'; break;
            case 1: bytes[11] = 14; break;
            case 2: bytes[12] = (byte)'X'; break;
            default: bytes = bytes[..32]; break;
        }

        var action = () => new UserDocumentationImage("images/state.png", bytes, null);

        action.Should().Throw<InvalidDataException>().WithMessage(corruption == 3 ? "*33 bytes to 256 KiB*" : "*not a PNG*");
    }

    [Fact]
    public void Image_bytes_above_the_size_bound_are_rejected()
    {
        var bytes = Png(1, 1);
        Array.Resize(ref bytes, UserDocumentationImage.MaximumBytes + 1);

        var action = () => new UserDocumentationImage("images/state.png", bytes, null);

        action.Should().Throw<InvalidDataException>().WithMessage("*33 bytes to 256 KiB*");
    }

    private static byte[] Png(int width, int height, byte fill = 0)
    {
        var bytes = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), (uint)width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20), (uint)height);
        bytes[^1] = fill;
        return bytes;
    }

    private static EmbeddedUserDocumentationProvider CreateImageProvider(params (string Name, byte[] Content)[] resources)
    {
        var content = resources.ToDictionary(item => item.Name, item => item.Content, StringComparer.Ordinal);
        return new EmbeddedUserDocumentationProvider(
            () => resources.Select(item => item.Name).ToArray(),
            name => content.TryGetValue(name, out var bytes) ? new MemoryStream(bytes, writable: false) : null);
    }

    private sealed class PagesOnlyProvider : IUserDocumentationProvider
    {
        public IReadOnlyList<UserDocumentationPage> GetPages() => [];

        public UserDocumentationPage GetStartPage() => throw new InvalidOperationException("No pages.");
    }

    private static UserDocumentationPage[] ReadRawGuideManifest()
    {
        var assembly = typeof(UserDocumentationPage).Assembly;
        var manifest = new List<UserDocumentationPage>();
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith("Kora.Docs.", StringComparison.Ordinal)
                || !name.EndsWith(".md", StringComparison.Ordinal))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"Missing raw guide resource: {name}");
            using var reader = new StreamReader(stream);
            var markdown = reader.ReadToEnd();
            using var lines = new StringReader(markdown);
            string? title = null;
            while (lines.ReadLine() is { } line)
            {
                var heading = line.Trim();
                if (heading.StartsWith("# ", StringComparison.Ordinal))
                {
                    title = heading[2..].Trim();
                    break;
                }
            }

            title.Should().NotBeNullOrWhiteSpace(because: $"raw resource {name} must have a title");
            manifest.Add(new UserDocumentationPage(name["Kora.Docs.".Length..^".md".Length], title!, markdown));
        }

        manifest.Should().NotBeEmpty();
        manifest.Select(page => page.Id).Should().OnlyHaveUniqueItems();
        return manifest.ToArray();
    }

    private static void AssertInventoryMatchesManifest(
        IReadOnlyList<UserDocumentationPage> catalogue,
        IReadOnlyList<UserDocumentationPage> manifest)
    {
        // These are the fixed navigation slots; all other guides use their source title.
        string[] preferred =
        [
            "readme",
            "getting-started",
            "voice-and-audio",
            "responses-and-calls",
            "settings",
            "settings-appearance-and-voice",
            "session-permission-levels",
            "commands",
            "commands-records-and-devices",
            "commands-window-tasks",
            "commands-settings-tasks",
            "commands-tasks",
            "tools-and-built-in-skills",
            "customizations",
            "instruction-editor",
            "conversation-instructions",
            "windows-and-tray",
            "sessions-window",
            "data-storage",
            "privacy-safety-and-logs",
            "skill-and-task-execution-design",
            "troubleshooting",
        ];
        var expected = manifest.Select((page, index) => (Page: page, ManifestIndex: index)).ToArray();
        Array.Sort(expected, (left, right) =>
        {
            var leftSlot = Array.IndexOf(preferred, left.Page.Id);
            var rightSlot = Array.IndexOf(preferred, right.Page.Id);
            var navigation = (leftSlot < 0 ? preferred.Length : leftSlot)
                .CompareTo(rightSlot < 0 ? preferred.Length : rightSlot);
            if (navigation != 0)
            {
                return navigation;
            }

            var title = StringComparer.CurrentCultureIgnoreCase.Compare(left.Page.Title, right.Page.Title);
            return title != 0 ? title : left.ManifestIndex.CompareTo(right.ManifestIndex);
        });

        catalogue.Should().Equal(expected.Select(item => item.Page));
    }

    private static EmbeddedUserDocumentationProvider CreateProvider(
        params (string Name, string Content)[] resources)
    {
        var content = resources.ToDictionary(
            item => item.Name,
            item => item.Content,
            StringComparer.Ordinal);
        return new EmbeddedUserDocumentationProvider(
            () => resources.Select(item => item.Name).ToArray(),
            name => content.TryGetValue(name, out var markdown)
                ? new MemoryStream(Encoding.UTF8.GetBytes(markdown))
                : null);
    }
}