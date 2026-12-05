using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Tools;

namespace Kora.Application.Configuration;

/// <summary>
/// A volatile inert chat model suggestion bound to the chat's saved policy and app defaults when proposed. It is not a
/// review, preview or permission to write; the original user reviews and confirms it through the spoken route.
/// </summary>
internal sealed record SessionModelSuggestion(SessionModelProposal Proposal, SessionModelProposalInput Input,
    SessionProviderProfile Base, string App, HostRequest Source);
