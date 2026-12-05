using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;

namespace Kora.Core.UnitTests.Authorization.FileAccess;

internal static class FileAccessFixture
{
    internal static readonly Guid SystemVolume = Guid.Parse("11111111-1111-1111-1111-111111111111");
    internal static readonly Guid RemovableVolume = Guid.Parse("22222222-2222-2222-2222-222222222222");
    internal static readonly DateTimeOffset Created = new(2026, 12, 5, 1, 2, 3, TimeSpan.Zero);
    internal static readonly string HashA = new('a', 64);
    internal static readonly string HashB = new('b', 64);

    internal static FileAccessScriptIdentity Script(string hash = "") =>
        new("user.scripts", "photo-tidy", hash.Length == 0 ? HashA : hash);

    internal static FileAccessLocation At(string path, Guid? volume = null) =>
        new(volume ?? SystemVolume, FileAccessPath.Parse(path));

    internal static FileAccessLocations Locations() => new(
        [At(@"C:\Program Files\Kora"), At(@"C:\Users\me\AppData\Local\Kora")],
        [At(@"C:\Users\me"), At(@"C:\Users")],
        [At(@"C:\Windows"), At(@"C:\Program Files"), At(@"C:\Users\other")]);

    internal static HostRequest Run(HostId<SessionIdentity>? session = null) =>
        new(new(Guid.NewGuid()), session ?? new(Guid.NewGuid()), new(Guid.NewGuid()), RequestOrigin.LocalUi,
            new(Guid.NewGuid()));

    internal static WorkSessionAuthorization Session(HostRequest run, long generation = 1, bool active = true) =>
        new(run.SessionId, new(generation), active);

    internal static FileAccessRequest Request(string path = @"C:\Data\photos\a.jpg",
        FileAccessTargetKind kind = FileAccessTargetKind.File, FileAccessKind access = FileAccessKind.Read,
        FileAccessScriptIdentity? script = null) => new(script ?? Script(), At(path), kind, access);

    internal static FileAccessRule Rule(HostRequest run, FileAccessScope scope,
        FileAccessRuleEffect effect = FileAccessRuleEffect.Allow,
        OperationGrantScope lifetime = OperationGrantScope.Perpetual,
        FileAccessKind access = FileAccessKind.Read, FileAccessScriptIdentity? script = null, long generation = 1,
        DateTimeOffset? created = null) =>
        new(new(Guid.NewGuid()), new(1), effect, lifetime, script ?? Script(), access, scope, run.SessionId,
            new(generation), effect == FileAccessRuleEffect.Allow && lifetime == OperationGrantScope.Once ? run.InvocationId : null,
            RequestOrigin.LocalUi, created ?? Created);

    internal static FileAccessScope Folder(string path, Guid? volume = null) => new(At(path, volume), FileAccessCoverage.Subtree);
    internal static FileAccessScope Exact(string path, Guid? volume = null) => new(At(path, volume), FileAccessCoverage.Exact);
}
