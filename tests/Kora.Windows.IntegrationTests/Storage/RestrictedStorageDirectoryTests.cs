using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;

using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class RestrictedStorageDirectoryTests
{
    [WindowsFact]
    public void Current_database_skips_migration_chain_probes_but_requires_admission_and_exact_schema()
    {
        using var fixture = new OwnedStorageFixture();
        var token = TestContext.Current.CancellationToken;
        string[] tables = ["CREATE TABLE sample(value INTEGER) STRICT"];
        var admissions = 0;
        var probes = 0;
        SQLitePCL.strdelegate_authorizer observe = (_, operation, name, _, _, _) =>
        {
            if (operation == SQLitePCL.raw.SQLITE_PRAGMA && string.Equals(name, "user_version", StringComparison.Ordinal)) { probes++; }
            return SQLitePCL.raw.SQLITE_OK;
        };
        RestrictedSqliteMigration Step(int from) => new(from, from + 1, tables,
            static (_, _, _) => throw new InvalidOperationException("A current schema cannot migrate."));
        var database = new RestrictedSqliteDatabase(fixture, "Migration", "current.db", 1263489587,
            tables, Step(1), Step(2), Step(3), migrationAdmission: connection =>
            {
                admissions++;
                SQLitePCL.raw.sqlite3_set_authorizer(connection.Handle, observe, null).Should().Be(SQLitePCL.raw.SQLITE_OK);
            });
        using var lease = database.AcquireLease(out var created, token);
        using (database.Open(created, token)) { }
        using (var connection = database.Open(false, token))
        {
            admissions.Should().Be(1);
            probes.Should().Be(2, "only the current-version probe and final verification are needed");
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE unexpected(value INTEGER);";
            command.ExecuteNonQuery();
        }
        var reopen = () => database.Open(false, token);
        reopen.Should().Throw<InvalidDataException>().WithMessage("*tables, constraints, indexes or triggers*");
        admissions.Should().Be(2);
    }

    [WindowsFact]
    public void Foreign_owner_is_rejected_even_with_a_protected_full_control_rule_for_the_current_user()
    {
        using var fixture = new OwnedStorageFixture();
        using var identity = WindowsIdentity.GetCurrent();
        var directory = new RestrictedStorageDirectory(fixture);
        foreach (var owner in new[] { WellKnownSidType.WorldSid, WellKnownSidType.BuiltinAdministratorsSid })
        {
            var descriptor = new FileSecurity();
            descriptor.SetOwner(new SecurityIdentifier(owner, null));
            descriptor.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            descriptor.AddAccessRule(new(identity.User ?? throw new InvalidOperationException("The fixture profile is unavailable."),
                FileSystemRights.FullControl, AccessControlType.Allow));
            var before = descriptor.GetSecurityDescriptorBinaryForm();
            // Exercise the production owner policy in memory without changing an OS owner or requiring privilege.
            var verify = () => directory.VerifyPermissions(descriptor, requireProtected: true, allowSystemAdministrators: false);
            verify.Should().Throw<UnauthorizedAccessException>();
            descriptor.GetSecurityDescriptorBinaryForm().Should().Equal(before);
        }
    }

    [WindowsFact]
    public void Newly_created_lease_and_content_files_have_explicit_private_current_user_security()
    {
        using var fixture = new OwnedStorageFixture();
        using var identity = WindowsIdentity.GetCurrent();
        var directory = new RestrictedStorageDirectory(fixture);
        directory.CreateNew();
        using (directory.AcquireLease())
        {
            AssertPrivateFile(Path.Combine(directory.Root, "operation.lock"), identity.User);
        }
        var path = Path.Combine(directory.Artifacts, "synthetic.pending");
        using (var stream = directory.CreateNewFile(path, FileOptions.Asynchronous | FileOptions.WriteThrough))
        {
            stream.IsAsync.Should().BeTrue();
            stream.Length.Should().Be(0);
            AssertPrivateFile(path, identity.User);
        }
        using (directory.AcquireLease())
        {
            AssertPrivateFile(Path.Combine(directory.Root, "operation.lock"), identity.User);
        }
    }

    [WindowsFact]
    public void Create_new_cannot_replace_an_existing_file_or_repair_its_permissions()
    {
        using var fixture = new OwnedStorageFixture();
        var directory = new RestrictedStorageDirectory(fixture);
        directory.CreateNew();
        var path = Path.Combine(directory.Artifacts, "synthetic.pending");
        using (var stream = directory.CreateNewFile(path))
        {
            stream.Write("preserved synthetic bytes"u8);
        }
        var file = new FileInfo(path);
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null),
            FileSystemRights.Read, AccessControlType.Allow));
        file.SetAccessControl(security);
        var before = file.GetAccessControl().GetSecurityDescriptorBinaryForm();
        var create = () => directory.CreateNewFile(path);
        create.Should().Throw<IOException>();
        File.ReadAllBytes(path).Should().Equal("preserved synthetic bytes"u8.ToArray());
        file.GetAccessControl().GetSecurityDescriptorBinaryForm().Should().Equal(before);
    }

    [WindowsFact]
    public void Existing_permissive_lease_is_rejected_without_repair()
    {
        using var fixture = new OwnedStorageFixture();
        var directory = new RestrictedStorageDirectory(fixture);
        directory.CreateNew();
        using (directory.AcquireLease())
        {
        }
        var file = new FileInfo(Path.Combine(directory.Root, "operation.lock"));
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null),
            FileSystemRights.Read, AccessControlType.Allow));
        file.SetAccessControl(security);
        var before = file.GetAccessControl().GetSecurityDescriptorBinaryForm();
        var acquire = directory.AcquireLease;
        acquire.Should().Throw<UnauthorizedAccessException>();
        file.GetAccessControl().GetSecurityDescriptorBinaryForm().Should().Equal(before);
    }

    [WindowsFact]
    public void New_file_creation_cannot_escape_the_owned_partition()
    {
        using var fixture = new OwnedStorageFixture();
        var directory = new RestrictedStorageDirectory(fixture);
        directory.CreateNew();
        var path = Path.Combine(fixture.LocalRoot, "outside.pending");
        var create = () => directory.CreateNewFile(path);
        create.Should().Throw<UnauthorizedAccessException>();
        File.Exists(path).Should().BeFalse();
    }

    [Theory]
    [InlineData("Keys")]
    [InlineData("Artifacts")]
    public async Task Verification_pass_rejects_a_junction_managed_directory_after_its_parent_passed(string managed)
    {
        using var fixture = new OwnedStorageFixture();
        var directory = new RestrictedStorageDirectory(fixture);
        directory.CreateNew();
        var path = managed is "Keys" ? directory.Keys : directory.Artifacts;
        var elsewhere = Path.Combine(fixture.LocalRoot, "elsewhere");
        RestrictedStorageDirectory.CreateRestrictedDirectory(elsewhere, CurrentUser());
        Directory.Delete(path);
        await Junction(path, elsewhere);
        var checkedPaths = new HashSet<string>(StringComparer.Ordinal);
        var verify = () => directory.Verify(checkedPaths);
        verify.Should().Throw<UnauthorizedAccessException>().WithMessage("Reparse points*");
        checkedPaths.Should().Contain(directory.Root).And.NotContain(path);
    }

    [Fact]
    public async Task Database_file_pass_rejects_a_junction_ancestor_above_the_local_root()
    {
        using var fixture = new OwnedStorageFixture();
        var real = Path.Combine(fixture.LocalRoot, "real");
        RestrictedStorageDirectory.CreateRestrictedDirectory(real, CurrentUser());
        var paths = new Paths(Path.Combine(real, "Local"));
        RestrictedStorageDirectory.CreateRestrictedDirectory(paths.LocalRoot, CurrentUser());
        var database = new RestrictedSqliteDatabase(paths, "WalkDedup", "walk.db", 1263489587, ["CREATE TABLE sample(value INTEGER) STRICT"]);
        using (var lease = database.AcquireLease(out var created, TestContext.Current.CancellationToken))
        using (database.Open(created, TestContext.Current.CancellationToken)) { }
        database.VerifyFiles();
        var alias = Path.Combine(fixture.LocalRoot, "alias");
        await Junction(alias, real);
        var aliased = new RestrictedSqliteDatabase(new Paths(Path.Combine(alias, "Local")), "WalkDedup", "walk.db", 1263489587,
            ["CREATE TABLE sample(value INTEGER) STRICT"]);
        var verify = aliased.VerifyFiles;
        verify.Should().Throw<UnauthorizedAccessException>().WithMessage("Reparse points*");
    }

    [Fact]
    public async Task Ancestor_walk_still_checks_a_new_path_whose_parent_already_passed()
    {
        using var fixture = new OwnedStorageFixture();
        var target = Path.Combine(fixture.LocalRoot, "target");
        Directory.CreateDirectory(target);
        var junction = Path.Combine(fixture.LocalRoot, "junction");
        await Junction(junction, target);
        var checkedPaths = new HashSet<string>(StringComparer.Ordinal);
        RestrictedStorageDirectory.RejectReparseAncestors(fixture.LocalRoot, checkedPaths);
        checkedPaths.Should().Contain(fixture.LocalRoot);
        var walk = () => RestrictedStorageDirectory.RejectReparseAncestors(junction, checkedPaths);
        walk.Should().Throw<UnauthorizedAccessException>();
        checkedPaths.Should().NotContain(junction);
        walk.Should().Throw<UnauthorizedAccessException>("a rejected path is never recorded as checked");
    }

    private static async Task Junction(string alias, string target)
    {
        // A junction needs no developer-mode or symlink privilege.
        using var process = Process.Start(new ProcessStartInfo("cmd.exe")
        {
            Arguments = "/c mklink /J \"" + alias + "\" \"" + target + "\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        })!;
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        process.ExitCode.Should().Be(0);
    }

    private static SecurityIdentifier CurrentUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User ?? throw new InvalidOperationException("The fixture profile is unavailable.");
    }

    private sealed record Paths(string LocalRoot) : IApplicationDataPaths
    {
        public string RoamingRoot => Path.Combine(LocalRoot, "UnusedRoaming");
    }

    private static void AssertPrivateFile(string path, SecurityIdentifier? user)
    {
        var security = new FileInfo(path).GetAccessControl();
        security.GetOwner(typeof(SecurityIdentifier)).Should().Be(user);
        security.AreAccessRulesProtected.Should().BeTrue();
        var rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().ToArray();
        rules.Should().ContainSingle();
        rules[0].IdentityReference.Should().Be(user);
        rules[0].AccessControlType.Should().Be(AccessControlType.Allow);
        rules[0].FileSystemRights.Should().Be(FileSystemRights.FullControl);
        rules[0].IsInherited.Should().BeFalse();
    }
}
