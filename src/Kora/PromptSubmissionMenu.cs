using Avalonia.Automation;
using Avalonia.Controls;

using Kora.Core.Conversation;

namespace Kora;

/// <summary>The Send arrow: one explicit submission choice for a single message, beside the Settings-default Send action.</summary>
internal static class PromptSubmissionMenu
{
    internal static void Attach(Button arrow, Func<PromptSubmissionMode, Task> submit)
    {
        var flyout = new MenuFlyout();
        foreach (var mode in Enum.GetValues<PromptSubmissionMode>())
        {
            var label = PromptSubmissionDefaults.Describe(mode);
            var item = new MenuItem { Header = label };
            AutomationProperties.SetName(item, label + " for this message");
            item.Click += async (_, _) => await submit(mode);
            flyout.Items.Add(item);
        }
        arrow.Flyout = flyout;
    }
}
