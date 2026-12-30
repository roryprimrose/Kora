using System.Collections.Immutable;
using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    private static readonly ModelTurnConstraints CopilotConversationConstraints = new(2,
        ReadOnlyCapabilityCatalog.Descriptors.Select(tool => tool.Id)
            .Append(SettingsNavigationTool.Descriptor.Id).Append(SurfaceVisibilityTool.Id).Append(NotifyUserTool.Id)
            .Concat(ScreenTools.Descriptors.Select(tool => tool.Id)).ToImmutableArray(),
        ModelToolProtocol.MaximumCalls, ModelToolProtocol.MaximumRounds,
        ModelToolProtocol.MaximumInputUtf8Bytes, ModelToolProtocol.MaximumOutputUtf8Bytes,
        (int)ModelToolProtocol.Deadline.TotalMilliseconds);
}
