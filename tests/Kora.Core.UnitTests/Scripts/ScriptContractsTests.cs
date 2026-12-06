using AwesomeAssertions;

using Kora.Core.Authorization;
using Kora.Core.Customizations;
using Kora.Core.Scripts;

namespace Kora.Core.UnitTests.Scripts;

public sealed class ScriptContractsTests
{
    [Theory]
    [InlineData(@"\\server\share\a.txt")]
    [InlineData(@"C:\a.txt:stream")]
    [InlineData(@"C:\Data\..\a.txt")]
    [InlineData(@"relative\a.txt")]
    public void File_bridge_rejects_nonlocal_or_ambiguous_paths_before_authority(string path) =>
        FluentActions.Invoking(() => new ScriptFileRequest(ScriptFileOperation.Read, path).Validate()).Should().Throw<InvalidDataException>();

    [Fact]
    public void File_bridge_validates_destinations_and_utf8_content_bounds()
    {
        new ScriptFileRequest(ScriptFileOperation.Write, @"C:\a.txt", Content: new string('x', 65_536)).Validate();
        FluentActions.Invoking(() => new ScriptFileRequest(ScriptFileOperation.Write, @"C:\a.txt", Content: new string('\u00e9', 32_769)).Validate())
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ScriptFileRequest(ScriptFileOperation.Copy, @"C:\a.txt", Destination: @"\\server\share\a.txt").Validate())
            .Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void File_bridge_rejects_shapes_that_would_ignore_content_or_claim_a_directory_write()
    {
        foreach (var request in new[]
        {
            new ScriptFileRequest(ScriptFileOperation.Write, @"C:\Data", Kora.Core.Authorization.FileAccess.FileAccessTargetKind.Folder, Content: "x"),
            new ScriptFileRequest(ScriptFileOperation.List, @"C:\a.txt"),
            new ScriptFileRequest(ScriptFileOperation.Copy, @"C:\a.txt", Destination: @"C:\b.txt", Content: "ignored"),
            new ScriptFileRequest(ScriptFileOperation.Move, @"C:\", Destination: @"C:\b"),
            new ScriptFileRequest(ScriptFileOperation.Read, @"C:\a.txt", Content: null!),
        })
        { FluentActions.Invoking(request.Validate).Should().Throw<InvalidDataException>(); }
    }

    [Fact]
    public void File_bridge_accepts_each_operation_with_its_supported_target_and_options()
    {
        foreach (var request in new[]
        {
            new ScriptFileRequest(ScriptFileOperation.Read, @"C:\a.txt"),
            new ScriptFileRequest(ScriptFileOperation.Write, @"C:\a.txt", Content: "write"),
            new ScriptFileRequest(ScriptFileOperation.Append, @"C:\a.txt", Content: "append"),
            new ScriptFileRequest(ScriptFileOperation.Create, @"C:\a.txt", Content: "create"),
            new ScriptFileRequest(ScriptFileOperation.Create, @"C:\Data", Kora.Core.Authorization.FileAccess.FileAccessTargetKind.Folder),
            new ScriptFileRequest(ScriptFileOperation.List, @"C:\Data", Kora.Core.Authorization.FileAccess.FileAccessTargetKind.Folder, Recurse: true, Filter: new string('x', 256), OnlyFiles: true),
            new ScriptFileRequest(ScriptFileOperation.List, @"C:\Data", Kora.Core.Authorization.FileAccess.FileAccessTargetKind.Folder, OnlyFolders: true),
            new ScriptFileRequest(ScriptFileOperation.Exists, @"C:\a.txt", DetectKind: true),
            new ScriptFileRequest(ScriptFileOperation.Delete, @"C:\a.txt", Recurse: true, DetectKind: true),
            new ScriptFileRequest(ScriptFileOperation.Copy, @"C:\a.txt", Destination: @"C:\b.txt", DetectKind: true),
            new ScriptFileRequest(ScriptFileOperation.Move, @"C:\a.txt", Destination: @"C:\b.txt", DetectKind: true),
        })
        { request.Validate(); }
    }

    [Fact]
    public void File_bridge_rejects_unsupported_options_before_the_host_can_open_a_target()
    {
        foreach (var request in new[]
        {
            new ScriptFileRequest((ScriptFileOperation)99, @"C:\a.txt"),
            new ScriptFileRequest(ScriptFileOperation.Read, @"C:\a.txt", (Kora.Core.Authorization.FileAccess.FileAccessTargetKind)99),
            new ScriptFileRequest(ScriptFileOperation.List, @"C:\Data", Kora.Core.Authorization.FileAccess.FileAccessTargetKind.Folder, Filter: new string('x', 257)),
            new ScriptFileRequest(ScriptFileOperation.Read, @"C:\Data", Kora.Core.Authorization.FileAccess.FileAccessTargetKind.Folder),
            new ScriptFileRequest(ScriptFileOperation.Append, @"C:\Data", Kora.Core.Authorization.FileAccess.FileAccessTargetKind.Folder),
            new ScriptFileRequest(ScriptFileOperation.Read, @"C:\a.txt", DetectKind: true),
            new ScriptFileRequest(ScriptFileOperation.Write, @"C:\a.txt", DetectKind: true),
            new ScriptFileRequest(ScriptFileOperation.Append, @"C:\a.txt", DetectKind: true),
            new ScriptFileRequest(ScriptFileOperation.Create, @"C:\a.txt", DetectKind: true),
            new ScriptFileRequest(ScriptFileOperation.List, @"C:\Data", Kora.Core.Authorization.FileAccess.FileAccessTargetKind.Folder, DetectKind: true),
            new ScriptFileRequest(ScriptFileOperation.Read, @"C:\a.txt", Filter: "*.txt"),
            new ScriptFileRequest(ScriptFileOperation.Read, @"C:\a.txt", OnlyFiles: true),
            new ScriptFileRequest(ScriptFileOperation.Read, @"C:\a.txt", OnlyFolders: true),
            new ScriptFileRequest(ScriptFileOperation.Read, @"C:\a.txt", Content: "ignored"),
            new ScriptFileRequest(ScriptFileOperation.Create, @"C:\Data", Kora.Core.Authorization.FileAccess.FileAccessTargetKind.Folder, Content: "ignored"),
            new ScriptFileRequest(ScriptFileOperation.Read, @"C:\a.txt", Destination: @"C:\b.txt"),
            new ScriptFileRequest(ScriptFileOperation.Copy, @"C:\a.txt"),
            new ScriptFileRequest(ScriptFileOperation.Move, @"C:\a.txt", Destination: @"C:\"),
            new ScriptFileRequest(ScriptFileOperation.Write, @"C:\a.txt", Recurse: true),
        })
        { FluentActions.Invoking(request.Validate).Should().Throw<InvalidDataException>(); }
    }

    [Theory]
    [InlineData(ScriptResourceKind.Program, @"c:\Users\me\notes.exe", @"C:\Users\me\notes.exe")]
    [InlineData(ScriptResourceKind.Program, @"D:\", @"D:\")]
    [InlineData(ScriptResourceKind.Program, @"C:\Windows\System32\cmd.exe", @"C:\Windows\System32\cmd.exe")]
    [InlineData(ScriptResourceKind.Program, @"\\server\share", @"\\server\share")]
    [InlineData(ScriptResourceKind.Program, @"\\server\share\a\b.exe", @"\\server\share\a\b.exe")]
    [InlineData(ScriptResourceKind.WebAddress, "HTTPS://Example.COM/some/page?token=secret", "https://example.com")]
    [InlineData(ScriptResourceKind.WebAddress, "http://127.0.0.1:8080/data", "http://127.0.0.1:8080")]
    public void Resources_are_kept_in_one_canonical_form_without_page_paths(ScriptResourceKind kind, string input, string expected)
    {
        var resource = ScriptResource.Create(kind, input);
        resource.Kind.Should().Be(kind);
        resource.Target.Should().Be(expected);
        resource.ToString().Should().Be(expected);
    }

    [Theory]
    [InlineData(ScriptResourceKind.Program, "")]
    [InlineData(ScriptResourceKind.Program, "relative\\path.txt")]
    [InlineData(ScriptResourceKind.Program, "C:")]
    [InlineData(ScriptResourceKind.Program, "C:relative")]
    [InlineData(ScriptResourceKind.Program, "C:/forward")]
    [InlineData(ScriptResourceKind.Program, @"C:\wild*card")]
    [InlineData(ScriptResourceKind.Program, @"C:\file.txt:stream")]
    [InlineData(ScriptResourceKind.Program, @"C:\folder\")]
    [InlineData(ScriptResourceKind.Program, @"C:\a\\b")]
    [InlineData(ScriptResourceKind.Program, @"C:\a\.\b")]
    [InlineData(ScriptResourceKind.Program, @"C:\a\..\b")]
    [InlineData(ScriptResourceKind.Program, @"C:\trailing.")]
    [InlineData(ScriptResourceKind.Program, @"C:\trailing ")]
    [InlineData(ScriptResourceKind.Program, "C:\\line\nbreak")]
    [InlineData(ScriptResourceKind.Program, @"\\server")]
    [InlineData(ScriptResourceKind.Program, @"\\\share")]
    [InlineData(ScriptResourceKind.Program, @"\\server\")]
    [InlineData(ScriptResourceKind.Program, @"\\server\share\")]
    [InlineData(ScriptResourceKind.Program, @"\\?\C:\device")]
    [InlineData(ScriptResourceKind.WebAddress, "not an address")]
    [InlineData(ScriptResourceKind.WebAddress, "ftp://example.com/file")]
    [InlineData(ScriptResourceKind.WebAddress, "http:///no-host")]
    [InlineData(ScriptResourceKind.WebAddress, "https://user:password@example.com/")]
    [InlineData(ScriptResourceKind.WebAddress, "file:///C:/Windows")]
    [InlineData((ScriptResourceKind)99, @"C:\file.txt")]
    public void Anything_but_a_full_program_path_or_web_address_is_refused(ScriptResourceKind kind, string input)
    {
        FluentActions.Invoking(() => ScriptResource.Create(kind, input)).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Resource_bounds_reject_null_and_overlong_values()
    {
        FluentActions.Invoking(() => ScriptResource.Create(ScriptResourceKind.Program, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => ScriptResource.Create(ScriptResourceKind.Program, @"C:\" + new string('a', ScriptResource.MaximumLength)))
            .Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Program_paths_compare_without_case_and_websites_compare_exactly()
    {
        var file = ScriptResource.Create(ScriptResourceKind.Program, @"C:\Data\Report.exe");
        var same = ScriptResource.Create(ScriptResourceKind.Program, @"c:\DATA\report.EXE");
        file.Should().Be(same);
        file.Equals((object)same).Should().BeTrue();
        file.GetHashCode().Should().Be(same.GetHashCode());
        ScriptResource.Create(ScriptResourceKind.Program, @"C:\x.txt").Equals(null).Should().BeFalse();
        var web = ScriptResource.Create(ScriptResourceKind.WebAddress, "https://example.com");
        file.Equals(web).Should().BeFalse();
        web.Should().Be(ScriptResource.Create(ScriptResourceKind.WebAddress, "https://EXAMPLE.com/other"));
        web.GetHashCode().Should().Be(ScriptResource.Create(ScriptResourceKind.WebAddress, "https://example.com/x").GetHashCode());
        web.Should().NotBe(ScriptResource.Create(ScriptResourceKind.WebAddress, "http://example.com"));
    }

    [Fact]
    public void Requests_reviews_problems_definitions_and_results_validate_their_bounds()
    {
        var file = ScriptResource.Create(ScriptResourceKind.Program, @"C:\a.txt");
        FluentActions.Invoking(() => new ScriptAccessRequest(null!, ScriptOperation.Run)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new ScriptAccessRequest(file, (ScriptOperation)99)).Should().Throw<InvalidDataException>();
        var request = new ScriptAccessRequest(file, ScriptOperation.Run);
        request.Resource.Should().Be(file);
        request.Operation.Should().Be(ScriptOperation.Run);

        FluentActions.Invoking(() => new ScriptProblem(1, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new ScriptProblem(0, "x")).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ScriptProblem(1, "")).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ScriptProblem(1, new string('x', 301))).Should().Throw<InvalidDataException>();
        var problem = new ScriptProblem(3, "Missing closing brace");
        problem.Line.Should().Be(3);
        problem.Message.Should().Be("Missing closing brace");

        var review = new ScriptStaticReview([request, request], [problem]);
        review.Resources.Should().ContainSingle();
        review.Problems.Should().ContainSingle();
        var many = Enumerable.Range(0, ScriptStaticReview.MaximumResources + 1)
            .Select(index => new ScriptAccessRequest(ScriptResource.Create(ScriptResourceKind.Program, $@"C:\f{index}.txt"), ScriptOperation.Run));
        FluentActions.Invoking(() => new ScriptStaticReview(many, [])).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ScriptStaticReview([null!], [])).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ScriptStaticReview([], Enumerable.Repeat(problem, 21))).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ScriptStaticReview([], [null!])).Should().Throw<InvalidDataException>();

        var definition = new ScriptRunDefinition("Name", "'text'", TimeSpan.FromSeconds(5));
        definition.Name.Should().Be("Name");
        definition.Text.Should().Be("'text'");
        definition.TimeLimit.Should().Be(TimeSpan.FromSeconds(5));
        FluentActions.Invoking(() => new ScriptRunDefinition(" ", "x", TimeSpan.FromSeconds(1))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new ScriptRunDefinition("n", " ", TimeSpan.FromSeconds(1))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new ScriptRunDefinition(new string('n', 201), "x", TimeSpan.FromSeconds(1))).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ScriptRunDefinition("line\nbreak", "x", TimeSpan.FromSeconds(1))).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ScriptRunDefinition("n", new string('x', ScriptRunDefinition.MaximumTextLength + 1), TimeSpan.FromSeconds(1)))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ScriptRunDefinition("n", "x", TimeSpan.Zero)).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ScriptRunDefinition("n", "x", ScriptRunDefinition.MaximumTimeLimit + TimeSpan.FromTicks(1)))
            .Should().Throw<InvalidDataException>();

        var result = new ScriptRunResult(ScriptRunOutcome.Invalid, problems: [problem]);
        result.Output.Should().BeEmpty();
        result.Truncated.Should().BeFalse();
        result.Problems.Should().Equal(problem);
        new ScriptRunResult(ScriptRunOutcome.Completed, "out", truncated: true).Problems.Should().BeEmpty();
        FluentActions.Invoking(() => new ScriptRunResult(ScriptRunOutcome.Completed, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new ScriptRunResult((ScriptRunOutcome)99)).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ScriptRunResult(ScriptRunOutcome.Completed, new string('x', ScriptRunResult.MaximumOutputLength + 1)))
            .Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void A_grant_target_label_is_presentation_metadata_with_its_own_bounds()
    {
        var target = new PermissionGrantTarget(PermissionGrantArtifactKind.Program, CustomizationScope.BuiltIn, @"C:\Tools\tool.exe");
        target.Label.Should().Be(@"C:\Tools\tool.exe");
        new PermissionGrantTarget(PermissionGrantArtifactKind.Program).Label.Should().BeNull();
        FluentActions.Invoking(() => new PermissionGrantTarget(PermissionGrantArtifactKind.Program, label: ""))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new PermissionGrantTarget(PermissionGrantArtifactKind.Program,
            label: new string('a', PermissionGrantTarget.MaximumLabelLength + 1))).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new PermissionGrantTarget(PermissionGrantArtifactKind.Program, label: "a\nb"))
            .Should().Throw<InvalidDataException>();
    }
}
