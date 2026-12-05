using System.Collections.Immutable;
using Kora.Core.Screen;

namespace Kora.Core.Dependencies;

/// <summary>Exact bounded host result bytes, structurally separate from instructions and user intent.</summary>
public sealed class ModelToolResultMessage : ModelToolMessage
{
    internal ModelToolResultMessage(string callId, string capabilityId, ImmutableArray<byte> result,
        ImmutableArray<CapturedScreenImage> images = default, Tools.ConversationResourceResultUse? resourceUse = null)
    {
        CallId = callId;
        CapabilityId = capabilityId;
        Result = result;
        Images = images.IsDefault ? [] : images;
        ResourceUse = resourceUse;
    }

    public string CallId { get; }
    public string CapabilityId { get; }
    public ImmutableArray<byte> Result { get; }
    internal Tools.ConversationResourceResultUse? ResourceUse { get; }

    /// <summary>Validated screenshots for vision transports; never part of <see cref="Result"/> or its byte charge.</summary>
    public ImmutableArray<CapturedScreenImage> Images { get; }
}
