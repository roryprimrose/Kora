using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Scripts;

namespace Kora.Application.Scripts;

/// <summary>
/// One permission question in a script run: the script itself before it runs, or one program or website
/// while it runs. A grant for the resource decides without asking. Scripts have no file or folder access
/// until a contained runner exists (D12), so there is no file or folder question.
/// </summary>
public sealed class ScriptPermissionReview
{
    internal const string ScriptSource = "script-review";
    internal const string AccessSource = "script-access";
    private const string HostPartition = "script-host";
    private static readonly string ResourceDefinition = Hash("kora.script-resource.v1");
    private static readonly string HostImplementation = Hash("kora.script-host.v1");
    private static readonly string CurrentUser = Hash("current-windows-user");
    private static readonly string NoTransformation = Hash("none");
    private static readonly QuestionOption[] Choices =
        [new("never", "Never"), new("once", "Allow once"), new("session", "Allow in this session"), new("perpetual", "Always allow")];
    private readonly Func<Func<ScriptAccessRequest, ScriptPermissionState>, string> describe;

    private ScriptPermissionReview(HostOperationProposal proposal, ImmutableArray<ExactOperationBinding> candidates,
        ImmutableArray<ScriptAccessRequest> listed, string sourceId, string reviewText,
        Func<Func<ScriptAccessRequest, ScriptPermissionState>, string> describe,
        string? scriptDigest, string spokenInterpretation)
    {
        Proposal = proposal;
        Candidates = candidates;
        Listed = listed;
        SourceId = sourceId;
        ReviewText = reviewText;
        this.describe = describe;
        ScriptDigest = scriptDigest;
        SpokenInterpretation = spokenInterpretation;
    }

    public HostOperationProposal Proposal { get; }
    /// <summary>The bindings whose grants decide this question: the proposal's binding.</summary>
    public ImmutableArray<ExactOperationBinding> Candidates { get; }
    /// <summary>Resources found in the script before it ran; empty for a resource question.</summary>
    public ImmutableArray<ScriptAccessRequest> Listed { get; }
    public string SourceId { get; }
    /// <summary>The complete script or resource shown under the question. User content: never log it.</summary>
    public string ReviewText { get; }
    public string? ScriptDigest { get; }
    internal SavedScriptInspection? Inspection { get; private init; }
    internal string SpokenInterpretation { get; }

    /// <summary>
    /// True for a script a model wrote: the session's Approve all level doesn't skip its review. Only the user's own
    /// Never, this-session or Always choice for the exact script decides it without asking.
    /// </summary>
    public bool AlwaysShown => IsAlwaysShown(Proposal);

    public static ScriptPermissionReview ForScript(HostRequest request, ScriptIdentity identity,
        ScriptRunDefinition script, ScriptStaticReview found)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(found);
        if (!string.Equals(Hash(script.Text), identity.ContentDigest, StringComparison.Ordinal))
        { throw new InvalidOperationException("The script changed before its permission review."); }
        var label = identity.ModelPurpose is { } purpose ? identity.Name + ": \"" + purpose + "\"" : identity.Name;
        var binding = new ExactOperationBinding("script.run", HostPartition, identity.Id, identity.ContentDigest,
            identity.ContentDigest, identity.ContentDigest, HostImplementation, Hash("run-reviewed-script"),
            identity.ContentDigest, CurrentUser, Hash("restricted-powershell-session"), NoTransformation, new(1),
            new(PermissionGrantArtifactKind.Tool, label: label));
        return new(CreateProposal(request, binding), [binding], found.Resources, ScriptSource,
            script.Text, state => ScriptText(identity, found, state), identity.ContentDigest,
            InterpretScript(found) + (identity.Inspection is null ? string.Empty : " " + RetentionNotice))
        { Inspection = identity.Inspection };
    }

    /// <summary>Whether a proposal is the pre-run review of a model-written script, which Approve all never answers.</summary>
    public static bool IsAlwaysShown(HostOperationProposal? proposal) =>
        proposal?.Binding is { ActionId: "script.run" } binding
        && binding.SkillId.StartsWith(ScriptIdentity.ModelPrefix, StringComparison.Ordinal);

    public static ScriptPermissionReview ForAccess(HostRequest request, string scriptName, ScriptAccessRequest access,
        ScriptIdentity? script = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptName);
        ArgumentNullException.ThrowIfNull(access);
        var binding = Binding(access.Resource);
        return new(CreateProposal(request, binding), [binding], [], AccessSource,
            Describe(access) + ":\n" + access.Resource.Target, _ => AccessText(scriptName, access),
            script?.ContentDigest, "The script wants to " + InterpretAccess(access) + ". " + AccessRisk(access.Resource.Kind)
                + " The exact resource is shown in Review details.");
    }

    /// <summary>The bindings whose grants decide this resource.</summary>
    public static ImmutableArray<ExactOperationBinding> Governing(ScriptResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        return [Binding(resource)];
    }

    internal QuestionSpec CreateSpec(Func<ScriptAccessRequest, ScriptPermissionState> state) =>
        new(describe(state), QuestionKind.SingleChoice, Choices, purpose: "authorization", sourceId: SourceId);

    private static string InterpretScript(ScriptStaticReview found)
    {
        var text = found.Resources.Length switch
        {
            0 => "I found no program or website requests in this script.",
            1 => "This script may " + InterpretAccess(found.Resources[0]) + ".",
            _ => string.Create(CultureInfo.InvariantCulture,
                $"This script may run {found.Resources.Count(item => item.Resource.Kind == ScriptResourceKind.Program)} programs and contact {found.Resources.Count(item => item.Resource.Kind == ScriptResourceKind.WebAddress)} websites."),
        };
        if (found.Resources.Any(item => item.Resource.Kind == ScriptResourceKind.Program))
        { text += " " + AccessRisk(ScriptResourceKind.Program); }
        if (found.Resources.Any(item => item.Resource.Kind == ScriptResourceKind.WebAddress))
        { text += " " + AccessRisk(ScriptResourceKind.WebAddress); }
        return text + " Scripts cannot use files or folders directly. I cannot tell everything this script will do from these checks."
            + " Anything it works out while running is checked when used. The full script is on screen in Review details.";
    }

    private static string InterpretAccess(ScriptAccessRequest access)
    {
        var resource = access.Resource;
        var name = resource.Kind == ScriptResourceKind.Program
            ? resource.Target[(resource.Target.LastIndexOf('\\') + 1)..]
            : new Uri(resource.Target).IdnHost;
        var shortName = name.Length is > 0 and <= 48
            && name.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');
        return Describe(access).ToLowerInvariant() + (shortName ? " " + name : " shown on screen");
    }

    private static string AccessRisk(ScriptResourceKind kind) => kind == ScriptResourceKind.Program
        ? "An allowed program runs with your Windows account access and can change files or contact the network."
        : "Website access covers every page on that website and may send data.";

    private static HostOperationProposal CreateProposal(HostRequest request, ExactOperationBinding binding) =>
        new(request, new(Guid.NewGuid()), new(1), binding, HostOperationEffect.BoundedWrite, HostInteractionLifetime.UntilAnswered);

    private static ExactOperationBinding Binding(ScriptResource resource)
    {
        var (action, kind) = resource.Kind == ScriptResourceKind.Program
            ? ("script.program", PermissionGrantArtifactKind.Program)
            : ("script.web", PermissionGrantArtifactKind.Uri);
        // Paths compare without case, as Windows does. A distinct skill identity per resource keeps one
        // resource's grants from being treated as changed content of another's.
        var identity = Hash(action + "\n" + (resource.Kind == ScriptResourceKind.WebAddress
            ? resource.Target : resource.Target.ToUpperInvariant()));
        return new(action, HostPartition, "resource." + identity, ResourceDefinition, ResourceDefinition, ResourceDefinition,
            HostImplementation, Hash("any-script-use"), identity, CurrentUser, identity, NoTransformation, new(1),
            new(kind, label: resource.Target));
    }

    private const string RetentionNotice = "Kora saves the script, model and purpose with your choice. "
        + "Allow in this session keeps them until the conversation ends or you remove the permission. "
        + "Always allow and Never keep them even after you delete the conversation, until the permission is removed. "
        + "Allow once and Cancel don't save a copy in Permissions.";

    private static string ScriptText(ScriptIdentity identity, ScriptStaticReview found,
        Func<ScriptAccessRequest, ScriptPermissionState> state)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Review the script \"{identity.Name}\" before it runs. Choose Review details to see the whole script.\n");
        if (identity.Inspection is { } inspection)
        {
            text.Append(CultureInfo.InvariantCulture,
                $"The model wrote this script. In the model's own words, it's for: \"{inspection.Purpose}\"\nModel: {inspection.Model}\n");
            text.Append(RetentionNotice).Append('\n');
        }
        if (found.Resources.IsEmpty)
        { text.Append("I didn't find any programs or websites in it.\n"); }
        else
        {
            text.Append("It may use:\n");
            var lines = found.Resources.Select(item => "- " + Describe(item) + " " + item.Resource.Target + " (" + State(state(item)) + ")")
                .ToArray();
            var shown = 0;
            foreach (var line in lines)
            {
                if (text.Length + line.Length > 3200) { break; }
                text.Append(line).Append('\n');
                shown++;
            }
            if (shown < lines.Length) { text.Append(CultureInfo.InvariantCulture, $"- and {lines.Length - shown} more\n"); }
        }
        text.Append("Anything the script works out while it runs is asked about when it needs it. ");
        text.Append("Scripts can't use files or folders yet. ");
        text.Append(identity.ModelPurpose is null
            ? "Always allow runs this script without this review next time, until the script changes."
            : "Always allow runs this exact script without this review next time; if the model changes anything in it, I ask again.");
        return text.ToString();
    }

    private static string AccessText(string name, ScriptAccessRequest access)
    {
        var target = access.Resource.Target;
        var text = $"The script \"{name}\" wants to {Describe(access).ToLowerInvariant()}:\n{(target.Length > 1500 ? target[..1500] + "..." : target)}\n";
        text += access.Resource.Kind == ScriptResourceKind.Program
            ? "If you allow it, the program runs with your normal Windows account access, so it can do anything you can.\n"
            : "Allowing a website covers every page on it.\n";
        return text + "Allow once covers only this use. Allow in this session lasts until this conversation ends. "
            + "Always allow and Never last until you remove them in Permissions. Cancel stops the script.";
    }

    private static string Describe(ScriptAccessRequest access)
    {
        var noun = access.Resource.Kind == ScriptResourceKind.Program ? "program" : "website";
        return (access.Operation == ScriptOperation.Run ? "Run " : "Contact ") + noun;
    }

    private static string State(ScriptPermissionState state) => state switch
    {
        ScriptPermissionState.Never => "set to Never",
        ScriptPermissionState.Session => "allowed in this session",
        ScriptPermissionState.Always => "always allowed",
        _ => "asks first",
    };

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
