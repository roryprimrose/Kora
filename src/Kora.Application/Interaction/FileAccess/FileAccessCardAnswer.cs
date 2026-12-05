using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;

namespace Kora.Application.Interaction.FileAccess;

/// <summary>An accepted card answer with its actual channel and the admission it must still satisfy at commit.</summary>
public sealed record FileAccessCardAnswer(FileAccessAnswer Answer, RequestOrigin Channel, Func<bool> Admitted);
