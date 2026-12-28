using Kora.Application.Hosting;
using Kora.Core.Automations;

using Microsoft.Extensions.DependencyInjection;

namespace Kora;

internal static class AutomationDispatchComposition
{
    internal static IServiceCollection AddAutomationDispatch(this IServiceCollection services) =>
        services.AddSingleton<IAutomationDispatcher, AutomationDispatcher>();
}
