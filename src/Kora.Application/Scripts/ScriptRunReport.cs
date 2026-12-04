using System.Globalization;
using System.Text;

using Kora.Core.Scripts;
using Kora.Core.Skills;

namespace Kora.Application.Scripts;

/// <summary>The readable result of one script run, shown in the conversation.</summary>
public sealed record ScriptRunReport(string Name, ScriptRunResult Result, FixedSessionAction? PendingAction)
{
    public bool Succeeded => Result.Outcome == ScriptRunOutcome.Completed;

    public string Title => Result.Outcome switch
    {
        ScriptRunOutcome.Completed => $"\"{Name}\" finished.",
        ScriptRunOutcome.CompletedWithErrors => $"\"{Name}\" finished with errors.",
        ScriptRunOutcome.Declined => $"\"{Name}\" didn't run.",
        ScriptRunOutcome.Invalid => $"\"{Name}\" has mistakes, so it didn't run.",
        ScriptRunOutcome.Cancelled => $"\"{Name}\" was stopped.",
        ScriptRunOutcome.TimedOut => $"\"{Name}\" took too long, so it was stopped.",
        ScriptRunOutcome.Unavailable => "Scripts can't run right now.",
        _ => $"\"{Name}\" couldn't finish.",
    };

    public string Body
    {
        get
        {
            var text = new StringBuilder();
            text.Append(Result.Outcome switch
            {
                ScriptRunOutcome.Declined => "You chose not to run it, or it's set to Never in Permission grants.",
                ScriptRunOutcome.Invalid => "PowerShell found these mistakes:",
                ScriptRunOutcome.Cancelled => "Anything it changed before it stopped stays changed.",
                ScriptRunOutcome.TimedOut => "Anything it changed before it stopped stays changed.",
                ScriptRunOutcome.Unavailable => "PowerShell 7 isn't ready. Set it up in Settings > Readiness, then try again.",
                ScriptRunOutcome.Failed => "Kora's script host stopped unexpectedly. Anything it changed before it stopped stays changed.",
                _ => Result.Output.Length == 0 ? "It didn't show any output." : string.Empty,
            });
            foreach (var problem in Result.Problems)
            { text.Append(CultureInfo.InvariantCulture, $"\nLine {problem.Line}: {problem.Message}"); }
            if (Result.Output.Length > 0)
            {
                if (text.Length > 0) { text.Append("\n\n"); }
                text.Append(Result.Output);
            }
            if (Result.Truncated) { text.Append("\n\nThe output was too long, so only the start is shown."); }
            if (PendingAction is { } action)
            {
                text.Append("\n\n").Append(ScriptPermissionReview.ActionName(action))
                    .Append(" was requested. Kora asks you to confirm it next.");
            }
            return text.ToString();
        }
    }
}
