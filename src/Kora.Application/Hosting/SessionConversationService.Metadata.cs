using System.Collections.Immutable;

using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    private ModelTurnConstraints? MetadataConstraints() => metadataTool?.IsAvailable == true
        ? new(3, ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation)
            .Select(tool => tool.Id).Append(SessionMetadataTool.Id).ToImmutableArray(),
            ModelToolProtocol.MaximumCalls, ModelToolProtocol.MaximumRounds,
            ModelToolProtocol.MaximumInputUtf8Bytes, ModelToolProtocol.MaximumOutputUtf8Bytes,
            (int)ModelToolProtocol.Deadline.TotalMilliseconds)
        : null;
}
