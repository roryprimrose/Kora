using Kora.Application.Network;
using Kora.Core.Network;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal WebPageApprovalPresenter? WebPagePresenter { get; set; }

    public Task SubmitWebPageAsync()
    {
        var command = WebPageCommand.Parse(composerBody, "Kora");
        if (command?.Address is not { } address || command.Error is not null)
        {
            conversationStatus = "To summarise a web page, type get web page followed by its full address (starting with http:// or https://). "
                + $"{AssistantNameDisplay.Current.Name} asks for permission to visit the site unless you've already allowed it. Nothing was sent.";
            NotifyConversation();
            return Task.CompletedTask;
        }
        _ = WebPageAccessBinding.DestinationDigest(address);
        return SubmitConversationCoreAsync(allowQuestion: false, pageAddress: address);
    }
}
