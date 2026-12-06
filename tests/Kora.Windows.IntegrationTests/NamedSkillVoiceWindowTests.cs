namespace Kora.Windows.IntegrationTests;

// Top-level so its catalog identity stays Namespace.Class.Method; a nested class adds '+', which the Windows
// test catalog rejects.
[Collection(nameof(HeadlessUiTestGroup))]
public sealed class NamedSkillVoiceWindowTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task ExactNamedWindowCommandsCompleteTheReviewedInvocationWithoutSpeakingTaskOrGuidance(bool voice, bool shared) =>
        new SessionsConversationTests().RunNamedSkillWindow(voice, shared, false, false, false, true);
}
