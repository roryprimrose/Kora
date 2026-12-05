using System.Text.Json;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Core.Interaction;
using Kora.Core.Mcp;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class NativeQuestionWindowContractTests
{
    [Theory]
    [InlineData("eligible")]
    [InlineData("numeric")]
    [InlineData("five")]
    [InlineData("long")]
    [InlineData("empty")]
    public void McpSchemaUsesFormsOnlyForBoundedFlatStringFields(string shape)
    {
        var properties = shape is "empty" ? new Dictionary<string, object>(StringComparer.Ordinal)
            : Enumerable.Range(0, shape is "five" ? 5 : 2).ToDictionary(index => index == 0 ? "Query_Name" : "context" + index,
                _ => shape is "numeric" ? (object)new { type = "integer", minimum = 0, maximum = 10 }
                    : new { type = "string", maxLength = shape is "long" ? 501 : 32 }, StringComparer.Ordinal);
        var schema = JsonSerializer.Serialize(new { type = "object", additionalProperties = false, properties,
            required = shape is "empty" ? Array.Empty<string>() : ["Query_Name"] });
        var tool = new McpModelTool("mcp.search", schema);
        var spec = McpNativeReview.CreateToolSpec(tool);
        if (shape is not "eligible") { spec.Should().BeNull(); return; }
        spec!.Fields.Select(field => field.Label).Should().Equal("Query_Name", "context1");
        spec.Fields.Select(field => field.Required).Should().Equal(true, false);
        var answer = new QuestionAnswer([], fields: [new("field-0", "quotes \" and \u754c"), new("field-1", " ")]);
        var json = McpNativeReview.SerializeFormArguments(spec, answer);
        using var parsed = JsonDocument.Parse(json);
        parsed.RootElement.EnumerateObject().Should().ContainSingle().Which.Name.Should().Be("Query_Name");
        parsed.RootElement.GetProperty("Query_Name").GetString().Should().Be("quotes \" and \u754c");
        new McpToolSchema(schema).ValidateArguments(json);
        FluentActions.Invoking(() => McpNativeReview.SerializeFormArguments(spec, new([])))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => McpNativeReview.SerializeFormArguments(spec,
            new([], fields: [new("field-0", new string('x', 33))]))).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => McpNativeReview.SerializeFormArguments(spec,
            new([], fields: [new("foreign", "reference")]))).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void CompleteEncodedMcpFormArgumentsCannotExceedTheSchemaEnvelope()
    {
        var schema = JsonSerializer.Serialize(new
        {
            type = "object", additionalProperties = false,
            properties = Enumerable.Range(0, 4).ToDictionary(index => "field" + index, _ => new { type = "string", maxLength = 500 }, StringComparer.Ordinal),
            required = Array.Empty<string>(),
        });
        var spec = McpNativeReview.CreateToolSpec(new("mcp.search", schema))!;
        var answer = new QuestionAnswer([], fields: spec.Fields.Select(field => new QuestionFieldAnswer(field.Id, new string('\u754c', 500))));
        spec.Accepts(answer, submitting: true).Should().BeTrue();
        FluentActions.Invoking(() => McpNativeReview.SerializeFormArguments(spec, answer))
            .Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task McpFormNativePresentationAndVoiceSubmissionKeepInputSeparateFromApproval(bool stale)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            var schema = """{"type":"object","additionalProperties":false,"properties":{"query":{"type":"string","maxLength":32},"context":{"type":"string","maxLength":32}},"required":["query"]}""";
            var spec = McpNativeReview.CreateToolSpec(new("mcp.search", schema))!;
            var question = (await fixture.RunAsync(() => fixture.Questions.CreateAsync(fixture.Request, spec,
                fixture.Time.Now.AddMinutes(1), fixture.Token))).Question!;
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), static () => true, fixture.Time, NullLogger<NativeQuestionViewModel>.Instance);
            var window = CreateWindow(model);
            try
            {
                await ShowAsync(window, model);
                window.FindControl<TextBox>("AnswerInput")!.IsVisible.Should().BeFalse();
                var fields = window.GetVisualDescendants().OfType<TextBox>().Where(text => text.Name is "field-0" or "field-1").ToArray();
                fields.Should().HaveCount(2);
                fields.Single(text => string.Equals(text.Name, "field-0", StringComparison.Ordinal)).Text = "reference";
                model.CanSubmit.Should().BeTrue();
                var target = model.CaptureQuestionVoiceCommand(static () => true)!;
                target.Should().NotBeNull();
                if (stale) { model.EditField(new("field-0", "changed")); }
                var result = await target.SubmitFormAsync!(Kora.Core.Hosting.RequestOrigin.ActivatedVoice, static () => true);
                result.Outcome.Should().Be(stale ? HostInteractionOutcome.Denied : HostInteractionOutcome.Answered);
                if (!stale)
                {
                    result.Question!.AnswerChannel.Should().Be(Kora.Core.Hosting.RequestOrigin.ActivatedVoice);
                    var json = McpNativeReview.SerializeFormArguments(spec, result.Question.Draft!);
                    json.Should().Be("""{"query":"reference"}""");
                    new McpToolSchema(schema).ValidateArguments(json);
                }

                fixture.Count("scoped_grants").Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PromptAndTemplateArgumentsUseOriginalNamesAndOptionalOmission(bool template)
    {
        var capability = template
            ? new McpCapability(McpCapabilityKind.ResourceTemplate, "https://example.com/{Query}{?context}", "Reference",
                """{"uriTemplate":"https://example.com/{Query}{?context}","name":"Reference"}""")
            : new McpCapability(McpCapabilityKind.Prompt, "reference", "Reference",
                """{"name":"reference","arguments":[{"name":"Query","required":true},{"name":"context","required":false}]}""");
        var spec = McpNativeReview.CreateContentSpec(capability)!;
        spec.Fields.Select(field => field.Label).Should().Equal("Query", "context");
        spec.Fields.Select(field => field.Required).Should().Equal(!template, false);
        var json = McpNativeReview.SerializeFormArguments(spec, new([], fields: [new("field-0", "original")]));
        json.Should().Be("""{"Query":"original"}""");
        if (template) { new McpResourceTemplate(capability.Id).Expand(json).Should().Be("https://example.com/original"); }
        else { McpCapabilityProtocol.ReadPromptArguments(capability, json).GetProperty("Query").GetString().Should().Be("original"); }
    }

    private static readonly string[] McpArgumentActions = ["ReviewQuestion", "SubmitAnswer", "CancelQuestion"];

    [Theory]
    [InlineData("submit")]
    [InlineData("cancel")]
    [InlineData("privacy")]
    [InlineData("expiry")]
    [InlineData("close")]
    public async Task McpArgumentsKeepCompleteSchemaKeyboardReadableAndInputSeparateFromApproval(string completion)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            fixture.Time.UseFrozenTimers = true;
            await fixture.InitializeAsync();
            var properties = Enumerable.Range(0, McpToolSchema.MaximumProperties).ToDictionary(
                index => "field" + index + new string('x', 58), _ => new { type = "string", maxLength = 512 },
                StringComparer.Ordinal);
            var schema = new McpToolSchema(JsonSerializer.Serialize(new
            {
                type = "object", additionalProperties = false, properties, required = properties.Keys.ToArray(),
            }));
            var arguments = JsonSerializer.Serialize(properties.ToDictionary(pair => pair.Key, _ => "reference", StringComparer.Ordinal))
                .Insert(1, new string('\n', 48));
            schema.ValidateArguments(arguments);
            var prompt = "Enter JSON arguments for mcp.search. Every required field must match this schema. "
                + "Submitting input is NOT approval to send it.\n" + schema.Json;
            var spec = new QuestionSpec(prompt, QuestionKind.Text, [],
                maximumTextLength: McpToolSchema.MaximumArgumentsUtf8Bytes, sourceId: "mcp-tool-arguments");
            var record = (await fixture.RunAsync(() => fixture.Questions.CreateAsync(
                fixture.Request, spec, fixture.Time.Now.AddMinutes(2), fixture.Token))).Question!;
            var eligible = true;
            var store = new NativeInteractionStore(fixture.Store, () => eligible);
            var model = new NativeQuestionViewModel(record, new(store, fixture.Time), new(store, fixture.Time),
                new(store, fixture.Time), () => eligible, fixture.Time, NullLogger<NativeQuestionViewModel>.Instance);
            var window = CreateWindow(model);
            try
            {
                await ShowAsync(window, model);
                var reader = window.FindControl<TextBox>("ExactReview")!;
                var input = window.FindControl<TextBox>("AnswerInput")!;
                reader.Text.Should().Be(prompt, "the entire selected schema must be readable before entering arguments");
                model.ReviewText.Should().BeEmpty("displaying a schema is not an explicit record review");
                reader.Focus().Should().BeTrue();
                window.KeyPress(Key.End, RawInputModifiers.Control, PhysicalKey.End, null);
                window.KeyRelease(Key.End, RawInputModifiers.Control, PhysicalKey.End, null);
                window.UpdateLayout();
                reader.CaretIndex.Should().Be(prompt.Length);
                reader.GetVisualDescendants().OfType<ScrollViewer>().Single().Offset.Y.Should().BeGreaterThan(0);
                reader.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "not schema" });
                reader.Text.Should().Be(prompt);
                RoutedEvent[] privateEvents = [TextBox.CopyingToClipboardEvent, TextBox.CuttingToClipboardEvent,
                    TextBox.PastingFromClipboardEvent];
                foreach (var routedEvent in privateEvents)
                {
                    var attempted = new RoutedEventArgs(routedEvent);
                    reader.RaiseEvent(attempted);
                    attempted.Handled.Should().BeTrue();
                }
                var context = new ContextRequestedEventArgs { RoutedEvent = Control.ContextRequestedEvent };
                reader.RaiseEvent(context);
                context.Handled.Should().BeTrue();
                input.Focus().Should().BeTrue();
                input.Text = arguments;
                window.UpdateLayout();
                input.Bounds.Height.Should().BeInRange(1, 120);
                reader.Bounds.Height.Should().BeGreaterThan(40);
                foreach (var name in McpArgumentActions)
                {
                    var button = window.FindControl<Button>(name)!;
                    var position = button.TranslatePoint(default, window)!.Value;
                    position.Y.Should().BeGreaterThanOrEqualTo(0);
                    (position.Y + button.Bounds.Height).Should().BeLessThanOrEqualTo(window.Bounds.Height);
                    button.Focus().Should().BeTrue();
                }
                var pending = (await fixture.Store.ReadQuestionsAsync(fixture.Request.SessionId, fixture.Token)).Single();
                pending.Status.Should().Be(QuestionStatus.Pending);
                pending.Draft.Should().BeNull("schema reading and local edits must not submit or persist arguments");
                model.Completion.IsCompleted.Should().BeFalse();
                fixture.Count("scoped_grants").Should().Be(0);
                await model.ReviewAsync();
                model.ReviewText.Should().NotBeEmpty();
                reader.Text.Should().Be(model.ReviewText);

                if (completion is "privacy") { eligible = false; model.RefreshEligibility(); }
                else if (completion is "expiry") { fixture.Time.Now = record.ExpiresAt; model.RefreshEligibility(); }
                else if (completion is "close") { window.Close(); }
                else
                {
                    var button = window.FindControl<Button>(completion is "submit" ? "SubmitAnswer" : "CancelQuestion")!;
                    button.Focus().Should().BeTrue();
                    window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                    window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                    await model.Completion.WaitAsync(fixture.Token);
                }
                var stored = (await fixture.Store.ReadQuestionsAsync(fixture.Request.SessionId, fixture.Token)).Single();
                stored.Proposal.Should().BeNull("argument entry can never create an execution approval");
                if (completion is "submit")
                {
                    stored.Status.Should().Be(QuestionStatus.Answered);
                    stored.Draft!.Text.Should().Be(arguments);
                    schema.ValidateArguments(stored.Draft.Text!);
                }
                else
                {
                    stored.Status.Should().NotBe(QuestionStatus.Answered);
                    stored.Draft.Should().BeNull();
                    await model.SubmitAsync();
                    model.CanSubmit.Should().BeFalse();
                }
                if (completion is "privacy" or "expiry")
                {
                    reader.Text.Should().BeNullOrEmpty();
                    input.Text.Should().BeNullOrEmpty();
                }
                fixture.Count("scoped_grants").Should().Be(0);
            }
            finally { window.Close(); }
            window.FindControl<TextBox>("ExactReview")!.Text.Should().BeNullOrEmpty();
            window.FindControl<TextBox>("AnswerInput")!.Text.Should().BeNullOrEmpty();
        });
    }
}
