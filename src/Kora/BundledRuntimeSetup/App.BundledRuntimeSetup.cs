using Kora.Windows.Skills.RuntimeSetup;

using Microsoft.Extensions.DependencyInjection;

namespace Kora;

public sealed partial class App
{
    private void BindBundledRuntimeSetup()
    {
        var setup = Services.GetRequiredService<WindowsBundledRuntimeSetup>();
        customizations!.BindRuntimeDescription(() => setup.Description);
        settingsWindow!.BindSkillRuntimeSetup(setup, () => OwnershipBridge.AdmissionRevision);
    }
}
