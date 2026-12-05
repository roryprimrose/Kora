using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Authorization.FileAccess;

using static Kora.Core.UnitTests.Authorization.FileAccess.FileAccessFixture;

namespace Kora.Core.UnitTests.Authorization.FileAccess;

public sealed class FileAccessLocationTests
{
    [Theory]
    [InlineData(@"c:\", @"C:\")]
    [InlineData(@"C:\Data\", @"C:\Data")]
    [InlineData("C:/Data/photos", @"C:\Data\photos")]
    [InlineData(@"d:\a b\.hidden\file.TXT", @"D:\a b\.hidden\file.TXT")]
    [InlineData(@"C:\COM10\console\CONSOLE.txt", @"C:\COM10\console\CONSOLE.txt")]
    [InlineData(@"C:\COMX\LPTa\PRNs", @"C:\COMX\LPTa\PRNs")]
    public void CanonicalDrivePathsNormalizeOnlyDriveLetterAndSeparators(string input, string expected)
    {
        FileAccessPath.Parse(input).Value.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("C:")]
    [InlineData("C:file")]
    [InlineData(@"1:\file")]
    [InlineData(@"C;\file")]
    [InlineData(@"\\server\share\file")]
    [InlineData(@"\\?\C:\file")]
    [InlineData(@"\\.\PhysicalDrive0")]
    [InlineData(@"C:\\file")]
    [InlineData(@"C:\a\\b")]
    [InlineData(@"C:\a\..\b")]
    [InlineData(@"C:\a\.\b")]
    [InlineData(@"C:\file.txt:secret")]
    [InlineData(@"C:\trailing.")]
    [InlineData(@"C:\trailing ")]
    [InlineData(@"C:\NUL")]
    [InlineData(@"C:\con.txt")]
    [InlineData(@"C:\aux .log")]
    [InlineData(@"C:\COM1")]
    [InlineData(@"C:\lpt9.dat")]
    [InlineData("C:\\COM\u00B9")]
    [InlineData("C:\\LPT\u00B2")]
    [InlineData("C:\\COM\u00B3")]
    [InlineData(@"C:\CONIN$")]
    [InlineData(@"C:\a*b")]
    [InlineData("C:\\a\u0001b")]
    public void NonCanonicalOrDevicePathsAreRejected(string? input)
    {
        FileAccessPath.TryParse(input, out var parsed).Should().BeFalse();
        parsed.Should().BeNull();
    }

    [Fact]
    public void OverlongPathsAndComponentsAreRejected()
    {
        FileAccessPath.TryParse(@"C:\" + new string('a', 256), out _).Should().BeFalse();
        FileAccessPath.TryParse(@"C:\" + new string('a', 255), out _).Should().BeTrue();
        FileAccessPath.TryParse(@"C:\" + string.Join('\\', Enumerable.Repeat(new string('a', 200), 170)), out _).Should().BeFalse();
        var parse = () => FileAccessPath.Parse(@"\\server\share");
        parse.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void ParentAppendAndContainmentAreComponentWiseAndIgnoreCaseAndDriveLetter()
    {
        var data = FileAccessPath.Parse(@"C:\Data");
        data.Parent!.IsDriveRoot.Should().BeTrue();
        data.Parent!.Parent.Should().BeNull();
        data.Append("photos").Value.Should().Be(@"C:\Data\photos");
        var append = () => data.Append("..");
        append.Should().Throw<InvalidDataException>();
        data.ContainsWithinVolume(FileAccessPath.Parse(@"E:\DATA\photos")).Should().BeTrue();
        data.ContainsWithinVolume(FileAccessPath.Parse(@"C:\Data2")).Should().BeFalse();
        data.ContainsWithinVolume(FileAccessPath.Parse(@"C:\")).Should().BeFalse();
        data.IsSameWithinVolume(FileAccessPath.Parse(@"C:\data\x")).Should().BeFalse();
        data.IsSameWithinVolume(FileAccessPath.Parse(@"E:\data")).Should().BeTrue();
        var nullContains = () => data.ContainsWithinVolume(null!);
        nullContains.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void EqualityIncludesDriveButIgnoresComponentCase()
    {
        var path = FileAccessPath.Parse(@"C:\Data");
        path.Equals(FileAccessPath.Parse(@"c:\DATA")).Should().BeTrue();
        path.GetHashCode().Should().Be(FileAccessPath.Parse(@"c:\DATA").GetHashCode());
        path.Equals(FileAccessPath.Parse(@"D:\Data")).Should().BeFalse();
        path.Equals((object)"C:\\Data").Should().BeFalse();
        path.ToString().Should().Be(@"C:\Data");
        path.Equals(null).Should().BeFalse();
    }

    [Fact]
    public void PersistedPathsRoundTripOnlyInCanonicalForm()
    {
        var path = FileAccessPath.Parse(@"C:\Data\a.txt");
        var json = JsonSerializer.Serialize(path);
        JsonSerializer.Deserialize<FileAccessPath>(json).Should().Be(path);
        var lowerDrive = () => JsonSerializer.Deserialize<FileAccessPath>("\"c:\\\\Data\"");
        lowerDrive.Should().Throw<JsonException>();
        var number = () => JsonSerializer.Deserialize<FileAccessPath>("12");
        number.Should().Throw<JsonException>();
    }

    [Fact]
    public void LocationsMatchByVolumeIdentityNotDriveLetter()
    {
        var removable = At(@"E:\Backups", RemovableVolume);
        removable.Contains(At(@"F:\backups\2026", RemovableVolume)).Should().BeTrue();
        removable.Contains(At(@"E:\Backups\2026", SystemVolume)).Should().BeFalse();
        removable.Contains(null!).Should().BeFalse();
        removable.IsSame(At(@"F:\BACKUPS", RemovableVolume)).Should().BeTrue();
        removable.IsSame(At(@"E:\Backups", SystemVolume)).Should().BeFalse();
        removable.IsSame(null!).Should().BeFalse();
        removable.Parent!.Path.IsDriveRoot.Should().BeTrue();
        removable.Parent!.Parent.Should().BeNull();
        removable.Append("x").Path.Value.Should().Be(@"E:\Backups\x");
        var empty = () => new FileAccessLocation(Guid.Empty, FileAccessPath.Parse(@"C:\"));
        empty.Should().Throw<InvalidDataException>();
        var missing = () => new FileAccessLocation(SystemVolume, null!);
        missing.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void PersistedLocationOmitsDerivedParent()
    {
        var json = JsonSerializer.Serialize(At(@"C:\Data"));
        json.Should().NotContain("Parent");
        JsonSerializer.Deserialize<FileAccessLocation>(json)!.IsSame(At(@"C:\Data")).Should().BeTrue();
    }

    [Fact]
    public void ScopesCoverExactOrSubtreeAndNarrowOnlyStrictly()
    {
        Exact(@"C:\Data\a.txt").Covers(At(@"C:\data\A.TXT")).Should().BeTrue();
        Exact(@"C:\Data").Covers(At(@"C:\Data\a.txt")).Should().BeFalse();
        Folder(@"C:\Data").Covers(At(@"C:\Data\a.txt")).Should().BeTrue();
        Folder(@"C:\Data").Covers(At(@"C:\Data2")).Should().BeFalse();

        Folder(@"C:\Data\sub").IsStrictlyWithin(Folder(@"C:\Data")).Should().BeTrue();
        Exact(@"C:\Data\a.txt").IsStrictlyWithin(Folder(@"C:\Data")).Should().BeTrue();
        Exact(@"C:\Data").IsStrictlyWithin(Folder(@"C:\Data")).Should().BeTrue();
        Folder(@"C:\Data").IsStrictlyWithin(Folder(@"C:\Data")).Should().BeFalse();
        Folder(@"C:\Data").IsStrictlyWithin(Exact(@"C:\Data")).Should().BeFalse();
        Exact(@"C:\Data").IsStrictlyWithin(Exact(@"C:\Data")).Should().BeFalse();
        Folder(@"C:\").IsStrictlyWithin(Folder(@"C:\Data")).Should().BeFalse();
        var nullOuter = () => Folder(@"C:\Data").IsStrictlyWithin(null!);
        nullOuter.Should().Throw<ArgumentNullException>();
        var invalid = () => new FileAccessScope(At(@"C:\Data"), (FileAccessCoverage)7);
        invalid.Should().Throw<InvalidDataException>();
        var missing = () => new FileAccessScope(null!, FileAccessCoverage.Exact);
        missing.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ScriptIdentitySeparatesExactRevisionFromSource()
    {
        var a = Script(HashA);
        a.IsSameSource(Script(HashB)).Should().BeTrue();
        a.Should().NotBe(Script(HashB));
        a.IsSameSource(new("user.scripts", "other", HashA)).Should().BeFalse();
        a.IsSameSource(new("bundled", "photo-tidy", HashA)).Should().BeFalse();
        a.IsSameSource(null!).Should().BeFalse();
        var invalid = () => new FileAccessScriptIdentity("User", "photo-tidy", HashA);
        invalid.Should().Throw<ArgumentException>();
        var digest = () => new FileAccessScriptIdentity("user", "photo-tidy", "ABC");
        digest.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RequestsRequireKnownKindsAndNeverNameADriveRootAsAFile()
    {
        Request(@"C:\Data\a.txt").TargetScope.Should().Be(Exact(@"C:\Data\a.txt"));
        Request(@"C:\Data", FileAccessTargetKind.Folder).TargetScope.Should().Be(Folder(@"C:\Data"));
        var root = () => Request(@"C:\", FileAccessTargetKind.File);
        root.Should().Throw<InvalidDataException>();
        var kind = () => Request(kind: (FileAccessTargetKind)9);
        kind.Should().Throw<InvalidDataException>();
        var access = () => Request(access: (FileAccessKind)9);
        access.Should().Throw<InvalidDataException>();
        var script = () => new FileAccessRequest(null!, At(@"C:\a"), FileAccessTargetKind.File, FileAccessKind.Read);
        script.Should().Throw<ArgumentNullException>();
        var target = () => new FileAccessRequest(Script(), null!, FileAccessTargetKind.File, FileAccessKind.Read);
        target.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void FailedResolutionCannotClaimSuccess()
    {
        FileAccessResolution.Failed(FileAccessResolutionStatus.NotFound).Location.Should().BeNull();
        var resolved = () => FileAccessResolution.Failed(FileAccessResolutionStatus.Resolved);
        resolved.Should().Throw<ArgumentOutOfRangeException>();
    }
}
