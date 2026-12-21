using System.Xml.Linq;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsViewModelTests
{
    [Fact]
    public void Native_retention_bindings_are_exact_passive_metadata_and_separate_review_confirmation_without_checkbox_save()
    {
        var source = Read("SessionInteractionView.axaml");
        var document = XDocument.Parse(source);
        source.Should().Contain("RetentionStatus").And.Contain("RetentionPreview")
            .And.Contain("CanKeepSession").And.Contain("CanUseOrdinaryRetention")
            .And.Contain("CanConfirmRetention").And.Contain("CanReadListedRetention")
            .And.Contain("name and messages are not read").And.Contain("CanConfirmRetentionApply");
        document.Descendants().Where(element => element.Name.LocalName is "CheckBox")
            .Should().NotContain(element => element.Attributes().Any(attribute =>
                attribute.Value.Contains("Retention", StringComparison.Ordinal)));
        var code = Read("SessionInteractionView.Reviews.cs");
        code.Should().Contain("model.RefreshRetentionAsync()").And.Contain("model.ReadExactRetentionAsync(fromList: true)")
            .And.Contain("model.CaptureRetentionPreview(true)").And.Contain("model.CaptureRetentionPreview(false)")
            .And.Contain("model.CaptureRetentionDecision(false)").And.Contain("model.CaptureRetentionDecision(true)")
            .And.Contain("RetireRetentionReview()");
        Read("SessionsWindowController.cs").Should().Contain("presentation?.Revoke()");
        Read("SessionsPresentationOwner.cs").Should().Contain("model.Close()");
    }
}
