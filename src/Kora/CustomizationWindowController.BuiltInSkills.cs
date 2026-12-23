using Kora.Application.ViewModels;
using Kora.Core.Customizations;
using Kora.Core.Dependencies;
using Kora.Core.Skills;
using Kora.Definitions.Skills;

namespace Kora;

// Run for a selected built-in skill: the guarded run is owned by BundledFixedActionController; this window only shows
// which exact package is selected and whether the PowerShell it needs is ready.
internal sealed partial class CustomizationWindowController
{
    private Action<SkillPackageSnapshot>? executeBundled;
    private Action<SkillPackageSnapshot>? executeBoundBundled;
    private bool controlSessionAvailable;
    private SkillPackageSnapshot? reviewedPackage;
    private CustomizationSource? pendingBuiltInSkill;
    private SkillPackageCatalogue? packages;

    private Func<string>? describeRuntime;
    internal string RuntimeDescription => describeRuntime?.Invoke() ?? "PowerShell setup isn't available.";

    internal void BindRuntimeDescription(Func<string> describe) => describeRuntime = describe;

    internal void BindBundledExecution(Action<SkillPackageSnapshot>? execute, Action<SkillPackageSnapshot>? executeBound = null)
    {
        executeBundled = execute;
        executeBoundBundled = executeBound;
        ShowBuiltInSkillRun();
    }

    internal void SetControlSessionAvailable(bool available)
    {
        controlSessionAvailable = available;
        ShowBuiltInSkillRun();
    }

    /// <summary>Whether the window currently shows exactly this built-in skill package.</summary>
    internal bool IsReviewing(SkillPackageSnapshot package) => Volatile.Read(ref reviewedPackage) is { } selected
        && window?.IsNativePresented == true
        && string.Equals(selected.DeclaredResourceDigest, package.DeclaredResourceDigest, StringComparison.Ordinal);

    internal Func<bool> CaptureBuiltInUse(SkillPackageSnapshot package)
    {
        var revision = catalogue.UseControlRevision;
        if (source is not { Scope: CustomizationScope.BuiltIn, Kind: CustomizationKind.Skill } item
            || !IsReviewing(package) || management.IsDisabled(item)) { return static () => false; }
        return () => ReferenceEquals(Volatile.Read(ref source), item) && IsReviewing(package)
            && !management.IsDisabled(item) && catalogue.UseControlRevision == revision;
    }

    /// <summary>Opens Customizations on Skills with the built-in skill selected, asking first about unsaved changes.</summary>
    internal async Task<bool> OpenBuiltInSkillAsync(string id, Func<bool> eligible)
    {
        if (disposed || !eligible()) { return false; }
        Open();
        if (window is not { } opened) { return false; }
        await WaitForOperation();
        if (!eligible() || !ReferenceEquals(window, opened) || busy || !Eligible()) { return false; }
        opened.Kind = CustomizationKind.Skill;
        opened.Search.Text = string.Empty;
        var item = sources.FirstOrDefault(candidate => candidate is { Scope: CustomizationScope.BuiltIn, Kind: CustomizationKind.Skill }
            && string.Equals(candidate.Id, id, StringComparison.Ordinal));
        if (item is null) { return false; }
        pendingBuiltInSkill = item;
        try
        {
            var operation = Run("Open built-in skill");
            active = operation;
            await operation;
        }
        finally { pendingBuiltInSkill = null; }
        return eligible() && ReferenceEquals(window, opened)
            && string.Equals(Volatile.Read(ref reviewedPackage)?.Manifest.Id, id, StringComparison.Ordinal);
    }

    /// <summary>Opens Customizations on the Skills type, where the built-in skills are listed.</summary>
    internal bool ShowSkills(Func<bool> eligible)
    {
        if (disposed || !eligible()) { return false; }
        Open();
        if (window is not { } opened || !eligible()) { return false; }
        opened.Kind = CustomizationKind.Skill;
        return true;
    }

    private SkillPackageSnapshot? SelectedPackage()
    {
        if (source is not { Scope: CustomizationScope.BuiltIn, Kind: CustomizationKind.Skill } selected) { return null; }
        packages ??= EmbeddedSkillCatalogue.Load();
        return packages.Packages.SingleOrDefault(package => string.Equals(package.Manifest.Id, selected.Id, StringComparison.Ordinal));
    }

    private void ShowBuiltInSkillRun()
    {
        var package = window is null ? null : SelectedPackage();
        Volatile.Write(ref reviewedPackage, package);
        if (window is not { } opened) { return; }
        var needsPowerShell = package?.Manifest.Runtime.StartsWith("powershell", StringComparison.OrdinalIgnoreCase) == true;
        opened.SetBuiltInSkillRun(package is not null && executeBundled is not null && !management.IsDisabled(source!),
            controlSessionAvailable && executeBoundBundled is not null,
            needsPowerShell && main.PowerShellDependency?.Readiness != DependencyReadiness.Ready);
    }

    private void RunBuiltInSkill(bool lastSession)
    {
        if (busy || window is not { IsNativePresented: true } opened || SelectedPackage() is not { } package)
        { window?.Status.Text = "Select a built-in skill to run."; return; }
        if (!Eligible() || management.IsDisabled(source!))
        { opened.Status.Text = "Check that this skill is switched on in Skills before running it."; return; }
        var run = lastSession ? executeBoundBundled : executeBundled;
        if (run is null) { opened.Status.Text = "Built-in skill execution is not available in this window because its run service is missing. No safe run is available here."; return; }
        run(package);
    }
}
