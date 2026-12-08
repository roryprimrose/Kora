using System.Collections.Immutable;

using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed record SessionQueueCancellationPreparation(
    SessionWorkSnapshot Work, ImmutableArray<SessionQueueSelection> Selection, long ControlRevision,
    RequestOrigin Origin = RequestOrigin.LocalUi);
