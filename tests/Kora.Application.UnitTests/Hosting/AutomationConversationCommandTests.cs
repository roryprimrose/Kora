using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Automations;
using Kora.Core.Storage;

using Command = Kora.Application.Hosting.AutomationConversationCommand;

namespace Kora.Application.UnitTests.Hosting;

public sealed class AutomationConversationCommandTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 2, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("What did I miss?", typeof(Command.Missed))]
    [InlineData("show my automations", typeof(Command.List))]
    [InlineData("list my automations.", typeof(Command.List))]
    public void FixedPhrasesSelectOnlyReadOnlyCommands(string text, Type expected) =>
        Command.Parse(text, new Clock()).Should().BeOfType(expected);

    [Theory]
    [InlineData("Confirm automation", true)]
    [InlineData("cancel automation!", false)]
    public void DecisionsCarryOnlyTheSpokenChoice(string text, bool confirm) =>
        Command.Parse(text, new Clock()).Should().Be(new Command.Decision(confirm));

    [Theory]
    [InlineData("listen to item 2", 2, SessionAttentionAction.Listen)]
    [InlineData("Review 1", 1, SessionAttentionAction.Review)]
    [InlineData("dismiss, item 3.", 3, SessionAttentionAction.Dismiss)]
    [InlineData("snooze 4", 4, SessionAttentionAction.Snooze)]
    public void NumberedAttentionActionsNameTheirItemWithoutAListedPresentation(string text, int number,
        SessionAttentionAction action)
    {
        var follow = Command.Parse(text, new Clock()).Should().BeOfType<Command.FollowUp>().Subject;
        follow.Number.Should().Be(number);
        follow.Action.Should().Be(action);
        follow.OpenQuestion.Should().BeFalse();
    }

    [Theory]
    [InlineData("open question 2", 2)]
    [InlineData("answer question", null)]
    [InlineData("Answer item 1?", 1)]
    public void OpenQuestionPhrasesOnlyFocusAQuestion(string text, int? number) =>
        Command.Parse(text, new Clock()).Should().Be(new Command.FollowUp(text, number, null, OpenQuestion: true));

    [Fact]
    public void AttentionRepliesNeedACurrentListOrAnItemNumber()
    {
        var clock = new Clock();
        Command.Parse("why did it fail, item 2", clock).Should().Be(new Command.FollowUp("why did it fail?", 2, null));
        Command.Parse("why did they fail", clock, hasAttention: true)
            .Should().Be(new Command.FollowUp("why did they fail", null, null));
        Command.Parse("why did they fail", clock).Should().BeNull();
        Command.Parse("listen to", clock).Should().BeNull();
        Command.Parse("listen to", clock, hasAttention: true).Should().BeNull();
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("Approve.")]
    [InlineData("confirm")]
    [InlineData("retry!")]
    [InlineData("resume")]
    [InlineData("no")]
    public void DecisionWordsAfterAListNeverAnswerTheOriginalQuestion(string text) =>
        Command.Parse(text, new Clock(), hasAttention: true).Should().BeOfType<Command.Clarify>()
            .Which.Message.Should().Contain("No decision was made");

    [Theory]
    [InlineData("what happened?", true)]
    [InlineData("tell me more about the report", true)]
    [InlineData("how do those compare", true)]
    [InlineData("hello there", false)]
    public void RelatedQuestionsFollowUpOnlyWithACurrentList(string text, bool related)
    {
        var clock = new Clock();
        var parsed = Command.Parse(text, clock, hasAttention: true);
        if (related) { parsed.Should().Be(new Command.FollowUp(text, null, null)); }
        else { parsed.Should().BeNull(); }
        Command.Parse(text, clock).Should().BeNull();
    }

    [Theory]
    [InlineData("pause automation Builds", AutomationAction.Pause)]
    [InlineData("Resume automation Builds", AutomationAction.Resume)]
    [InlineData("delete automation Builds", AutomationAction.Delete)]
    [InlineData("skip automation Builds", AutomationAction.Skip)]
    [InlineData("run automation Builds now", AutomationAction.RunNow)]
    public void ManagementCommandsIdentifyTheAutomationByName(string text, AutomationAction action) =>
        Command.Parse(text, new Clock()).Should().Be(new Command.Change(action, "Builds"));

    [Theory]
    [InlineData("run automation Builds", "Run automation <name> now")]
    [InlineData("edit automation Builds", "Edit automation <name> to")]
    [InlineData("edit automation Builds to hello", "Edit automation <name> to")]
    [InlineData("edit automation to check at 9 am daily", "Edit automation <name> to")]
    public void IncompleteManagementCommandsExplainTheExpectedForm(string text, string help) =>
        Command.Parse(text, new Clock()).Should().BeOfType<Command.Clarify>().Which.Message.Should().Contain(help);

    [Fact]
    public void EditKeepsTheNamedAutomationAndReplacesPromptAndSchedule()
    {
        var edit = Command.Parse("edit automation Builds to check builds at 9:30 am on weekdays", new Clock())
            .Should().BeOfType<Command.Change>().Subject;
        edit.Action.Should().Be(AutomationAction.Edit);
        edit.Name.Should().Be("Builds");
        edit.Prompt.Should().Be("check builds");
        edit.Schedule.Should().Be(new AutomationSchedule(AutomationFrequency.Weekdays, "UTC",
            LocalTime: new TimeOnly(9, 30)));
    }

    [Theory]
    [InlineData("every day", AutomationFrequency.Daily)]
    [InlineData("daily", AutomationFrequency.Daily)]
    [InlineData("weekdays", AutomationFrequency.Weekdays)]
    public void RepeatingSchedulesUseTheLocalZone(string period, AutomationFrequency frequency) =>
        Command.Parse($"Check builds at 7 pm {period}.", new Clock()).Should().Be(new Command.Change(
            AutomationAction.Create, "Check builds", "Check builds",
            new(frequency, "UTC", LocalTime: new TimeOnly(19, 0))));

    [Fact]
    public void TodayCreatesOneFutureRunAndRejectsAPassedTime()
    {
        var clock = new Clock();
        Command.Parse("Check builds at 1 pm today", clock).Should().Be(new Command.Change(AutomationAction.Create,
            "Check builds", "Check builds", new(AutomationFrequency.Once, "UTC", Now.AddHours(1))));
        Command.Parse("Check builds at 12 pm today", clock).Should().BeOfType<Command.Clarify>()
            .Which.Message.Should().StartWith("That time isn't available later today.");
    }

    [Fact]
    public void RemindersOnlyRecordANoticeAndValidateTheirSubject()
    {
        var clock = new Clock();
        var reminder = Command.Parse("remind me in 30 minutes to call John", clock).Should().BeOfType<Command.Change>().Subject;
        reminder.Name.Should().Be("call John");
        reminder.Prompt.Should().Contain("only to remind me to call John").And.Contain("Do not perform the action");
        reminder.Schedule.Should().Be(new AutomationSchedule(AutomationFrequency.Once, "UTC", Now.AddMinutes(30)));
        Command.Parse("remind me in 1 minute to stretch", clock).Should().BeOfType<Command.Change>();
        Command.Parse("remind me in 0 minutes to stretch", clock).Should().BeOfType<Command.Clarify>();
        Command.Parse("remind me later", clock).Should().BeOfType<Command.Clarify>();
        Command.Parse("remind me in 5 minutes to " + new string('x', 501), clock).Should().BeOfType<Command.Clarify>()
            .Which.Message.Should().Contain("500 characters");
    }

    [Theory]
    [InlineData("schedule a build check")]
    [InlineData("do the report at lunch")]
    [InlineData("check builds at 13 pm every day")]
    [InlineData("\u200B at 9 am daily")]
    public void UnclearSchedulesAskForTheTaskAndAFutureTime(string text) =>
        Command.Parse(text, new Clock()).Should().BeOfType<Command.Clarify>();

    [Theory]
    [InlineData("do the report")]
    [InlineData("check the builds")]
    public void OrdinaryRequestsAreNotAutomationCommands(string text) =>
        Command.Parse(text, new Clock()).Should().BeNull();

    [Fact]
    public void TodayNeverResolvesASkippedDaylightSavingTime()
    {
        var sydney = TimeZoneInfo.FindSystemTimeZoneById("AUS Eastern Standard Time");
        var beforeGap = new SydneyClock(sydney, new DateTimeOffset(2026, 10, 3, 15, 0, 0, TimeSpan.Zero));
        Command.Parse("Check builds at 2:30 am today", beforeGap).Should().BeOfType<Command.Clarify>()
            .Which.Message.Should().StartWith("That time isn't available later today.");
    }

    private sealed class SydneyClock(TimeZoneInfo zone, DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => zone;
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
