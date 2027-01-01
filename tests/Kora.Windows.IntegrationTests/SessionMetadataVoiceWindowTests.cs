namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionMetadataVoiceWindowTests
{
    [Theory]
    [InlineData("native")]
    [InlineData("confirm")]
    [InlineData("delivery")]
    [InlineData("cancel")]
    [InlineData("generic")]
    [InlineData("unavailable")]
    [InlineData("close")]
    [InlineData("edit")]
    [InlineData("caller-edit")]
    [InlineData("subject-edit")]
    [InlineData("privacy")]
    [InlineData("owner")]
    [InlineData("capture")]
    [InlineData("rename")]
    [InlineData("ledger")]
    public Task ExactLocalMetadataDisclosureUsesOneReplyAndNeverSpeaksSnapshotQuestionOrAnswer(string boundary) =>
        new SessionsConversationTests().RunMetadataDisclosureWindow(boundary);
}
