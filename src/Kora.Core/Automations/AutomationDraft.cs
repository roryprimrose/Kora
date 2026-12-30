using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Core.Automations;

public sealed record AutomationDraft(string Name, string Prompt, AutomationSchedule Schedule, ProviderProfileTuple Model)
{
    public static bool SamePinnedModel(ProviderProfileTuple left, ProviderProfileTuple right) =>
        ProviderProfileRules.SameChoice(left, right) && left.ModelBinding == right.ModelBinding;

    public void Validate()
    {
        if (Name is null || Prompt is null || Schedule is null)
        { throw new InvalidDataException("Enter a name, prompt and schedule."); }
        _ = new SessionName(Name);
        ConversationText.RequireNoCredentials(Name);
        ConversationText.Validate(Prompt, submission: true);
        Schedule.Validate();
        ProviderProfileRules.ValidateTuple(Model);
        if (!ProviderProfileRules.ActiveServices.Contains(Model.Service))
        { throw new InvalidDataException("Choose an available AI service."); }
    }
}
