using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Application.Interaction.FileAccess;
using Kora.Application.UnitTests.Interaction.FileAccess;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

using static Kora.Application.UnitTests.Interaction.FileAccess.FileAccessHarness;

namespace Kora.Application.UnitTests.Interaction;

public sealed partial class ExactGrantsViewModelTests
{
    [Fact]
    public async Task InventoryListsFileAccessRulesAsTypedRowsAndDisclosesAFurtherPage()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        files.Seed(Folder(@"C:\Data"));
        var service = new PermissionGrantManagementService(f.Store, fileAccess: files.Store);
        var inventory = await service.ReadAsync(ExactGrantQuery.Unfiltered, null, f.Token);
        inventory.Grants.OfType<FileAccessPermissionGrant>().Should().ContainSingle()
            .Which.ArtifactType.Should().Be("File access");
        inventory.MoreFileAccessRules.Should().BeFalse();
        for (var index = 0; index < 50; index++) { files.Seed(Folder(@"C:\Data\item" + index)); }
        inventory = await service.ReadAsync(ExactGrantQuery.Unfiltered, null, f.Token);
        inventory.Grants.OfType<FileAccessPermissionGrant>().Should().HaveCount(50);
        inventory.MoreFileAccessRules.Should().BeTrue();
        (await new PermissionGrantManagementService(f.Store).ReadAsync(ExactGrantQuery.Unfiltered, null, f.Token))
            .Grants.OfType<FileAccessPermissionGrant>().Should().BeEmpty();
    }

    [Fact]
    public void FileAccessRowsDescribeEffectLifetimeAccessAndProvenance()
    {
        using var files = new FileAccessHarness();
        var always = new FileAccessPermissionGrant(files.Seed(Folder(@"C:\Data"), access: FileAccessKind.Write));
        always.Name.Should().Be(@"C:\Data");
        always.Summary.Should().Be("File access: Allow write (always)");
        always.Detail.Should().Be("photo-tidy from user.scripts | folder and contents | revision 1 | uses 0");
        always.ArtifactScope.Should().Be("Unknown");
        new FileAccessPermissionGrant(files.Seed(Folder(@"C:\Data"), lifetime: OperationGrantScope.Once)).Summary
            .Should().Be("File access: Allow read (this run)");
        new FileAccessPermissionGrant(files.Seed(Folder(@"C:\Data"), lifetime: OperationGrantScope.Session)).Summary
            .Should().Be("File access: Allow read (this session)");
        new FileAccessPermissionGrant(files.Seed(Folder(@"C:\Data"), FileAccessRuleEffect.Never, access: FileAccessKind.Delete)).Summary
            .Should().Be("File access: Never allow delete (until removed)");
        var denied = new FileAccessPermissionGrant(files.Seed(Exact(@"C:\Data\a.txt"), FileAccessRuleEffect.Deny, OperationGrantScope.Session));
        denied.Summary.Should().Be("File access: Denied this session read (this session)");
        denied.Detail.Should().Contain("exact item");
    }

    [Fact]
    public async Task FileAccessRowsCanBeRemovedOrNarrowedOnlyInsideTheirScope()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var never = files.Seed(Folder(@"C:\Private"), FileAccessRuleEffect.Never);
        var allow = files.Seed(Folder(@"C:\Data"));
        var denied = files.Seed(Exact(@"C:\Data\a.txt"), FileAccessRuleEffect.Deny, OperationGrantScope.Session);
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store), managementView: true,
            fileAccess: new(control, files.Broker, files.Picker));
        await model.RefreshAsync(f.Token);
        model.FileAccessInspection.Should().StartWith("Select one file-access rule");
        PermissionGrantRow Row(FileAccessRule rule) => model.PermissionRows.Single(row =>
            row.Grant is FileAccessPermissionGrant grant && grant.Rule.Id == rule.Id);

        model.SelectedPermission = Row(never);
        model.FileAccessInspection.Should().Contain(@"Path: C:\Private (folder and contents)").And.Contain("(any revision)")
            .And.Contain("stays usable until it is closed");
        model.SelectedPermission = Row(denied);
        model.FileAccessInspection.Should().Contain("(exact item)");
        model.NarrowFileAccessRuleCommand.CanExecute(null).Should().BeFalse();
        model.SelectedPermission = Row(allow);
        model.FileAccessInspection.Should().Contain("(this exact script revision)");
        model.CanChangeFileAccessRule.Should().BeTrue();

        await model.NarrowFileAccessRuleAsync(f.Token);
        files.Store.Rules[allow.Id].Scope.Should().Be(Folder(@"C:\Data"));
        files.Picker.Result = @"C:\Elsewhere";
        await model.NarrowFileAccessRuleAsync(f.Token);
        model.Message.Should().Contain("Nothing changed");
        files.Picker.Result = @"\\server\share";
        await model.NarrowFileAccessRuleAsync(f.Token);
        model.Message.Should().Contain("Nothing changed");
        files.Picker.Result = @"C:\Data\gone";
        files.Broker.Resolutions[@"C:\Data\gone"] = new(FileAccessResolutionStatus.Resolved, At(@"C:\Data\gone"), false);
        await model.NarrowFileAccessRuleAsync(f.Token);
        files.Store.Rules[allow.Id].Scope.Should().Be(Folder(@"C:\Data"));
        files.Picker.Result = @"C:\Data\photos";
        files.Picker.During = () => { f.Access.CanControl = false; return Task.CompletedTask; };
        var retired = () => model.NarrowFileAccessRuleAsync(f.Token);
        await retired.Should().ThrowAsync<InvalidOperationException>();
        files.Store.Rules[allow.Id].Scope.Should().Be(Folder(@"C:\Data"));
        files.Picker.During = null;
        f.Access.CanControl = true;
        files.Picker.Result = @"C:\Data\photos";
        await model.NarrowFileAccessRuleAsync(f.Token);
        files.Store.Rules[allow.Id].Scope.Should().Be(Folder(@"C:\Data\photos"));
        model.Message.Should().Contain("narrowed in place");

        model.SelectedPermission = Row(files.Store.Rules[allow.Id]);
        await model.RevokeFileAccessRuleAsync(f.Token);
        files.Store.Rules[allow.Id].Status.Should().Be(OperationGrantStatus.Revoked);
        model.Message.Should().Contain("already opened handles stay usable");
        model.PermissionRows.Select(row => row.Grant).OfType<FileAccessPermissionGrant>().Should().HaveCount(2);
        var unselected = () => model.RevokeFileAccessRuleAsync(f.Token);
        await unselected.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task FileAccessRowsAreReadOnlyWithoutNativeManagementAndDiscloseTruncation()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        for (var index = 0; index <= 50; index++) { files.Seed(Folder(@"C:\Data\item" + index)); }
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store), managementView: true);
        await model.RefreshAsync(f.Token);
        model.Message.Should().EndWith("Only the first 50 file-access rules are shown.");
        model.SelectedPermission = model.PermissionRows.First(row => row.Grant is FileAccessPermissionGrant);
        model.CanChangeFileAccessRule.Should().BeFalse();
        model.RevokeFileAccessRuleCommand.CanExecute(null).Should().BeFalse();
        var change = () => model.RevokeFileAccessRuleAsync(f.Token);
        await change.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task FileAccessRuleChangesUseAFreshNativeControlRequest()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var rule = files.Seed(Folder(@"C:\Data"));
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        var narrowed = await control.NarrowAsync(rule, Folder(@"C:\Data\photos"), () => true, f.Token);
        narrowed.Scope.Should().Be(Folder(@"C:\Data\photos"));
        var revoked = await control.RevokeAsync(narrowed, () => true, f.Token);
        revoked.Status.Should().Be(OperationGrantStatus.Revoked);
        files.Store.Audits.Select(item => item.Request.Origin).Should().AllBeEquivalentTo(RequestOrigin.LocalUi);
        files.Store.Audits.Select(item => item.Request.RequestId).Distinct().Should().HaveCount(2);
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
        {
            var ambient = () => control.RevokeAsync(revoked, () => true, f.Token);
            await ambient.Should().ThrowAsync<InvalidOperationException>();
        }
    }
}
