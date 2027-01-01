using System.Diagnostics;
using System.Runtime.ExceptionServices;

using Avalonia;
using Avalonia.Controls;

using Kora.Application;
using Kora.Application.Auditing;
using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Dependencies;
using Kora.Application.Documentation;
using Kora.Application.Hosting;
using Kora.Application.Maintenance;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Artifacts;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Configuration;
using Kora.Core.Coordination;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Maintenance;
using Kora.Core.Storage;
using Kora.Core.Platform;
using Kora.Core.Presentation;
using Kora.Core.Skills;
using Kora.Application.Skills;
using Kora.Windows.Skills;
using Kora.Core.Voice;
using Kora.Definitions.Artifacts;
using Kora.Windows.Audio;
using Kora.Windows.Artifacts;
using Kora.Windows.Communication;
using Kora.Windows.Coordination;
using Kora.Windows.Dependencies;
using Kora.Windows.Identity;
using Kora.Windows.Maintenance;
using Kora.Windows.Session;
using Kora.Windows.Storage;
using Kora.Windows.Presentation;
using Kora.Controls;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Serilog;

namespace Kora;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var startupStarted = Stopwatch.GetTimestamp();
        var startupTimings = new StartupPhaseTimings(startupStarted);
        HostActivity.ConfigureW3C();
        if (args.Contains("--exit", StringComparer.Ordinal))
        {
#pragma warning disable VSTHRD002 // CLI-only entry before the Avalonia synchronization context; joins bounded IPC and process-exit observation.
            return ExitCommandStartup.RunAsync(args, WindowsInstanceCoordinator.RequestExitAsync,
                Console.Out, Console.Error, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
        }
        if (EvidenceCutoverRecoveryStartup.TryRun(args, RecoverEvidenceCutover, Console.Out, Console.Error,
            WindowsInstanceCoordinator.ReportStartupFailure, out var recoveryExitCode))
        {
            return recoveryExitCode;
        }
        SettingOverrideArguments settingOverrides;
        try
        {
            settingOverrides = SettingOverrideArguments.Parse(args);
            args = settingOverrides.RemainingArguments;
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine(exception.Message);
            WindowsInstanceCoordinator.ReportStartupFailure(exception.Message);
            return 1;
        }
        var ownershipBridge = new DesktopInstanceOwnershipBridge();
        WindowsInstanceCoordinator coordinator;
        Task storagePreparation;
        try
        {
            startupTimings.Mark(StartupPhase.ManagedEntryPreparation);
            storagePreparation = StartupStoragePreparation.Start();
            coordinator = new WindowsInstanceCoordinator(ownershipBridge);
            startupTimings.Mark(StartupPhase.InstanceVerification);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            WindowsInstanceCoordinator.ReportStartupFailure(
                "Kora could not verify its Windows instance ownership. Startup was stopped. No safe takeover is available from this message.");
            Console.Error.WriteLine("Startup ownership diagnostic: " + exception.GetType().FullName);
            return 1;
        }

        ExceptionDispatchInfo? failure = null;
        var exitCode = 0;
        try
        {
            using (coordinator)
            {
                var disposition = coordinator.Enter();
                startupTimings.Mark(StartupPhase.OwnershipAdmission);
                if (disposition != InstanceStartupDisposition.Owner)
                {
                    if (disposition == InstanceStartupDisposition.Denied)
                    {
                        coordinator.ShowFailure();
                        exitCode = 1;
                    }
                }
                else
                {
                    var safelyDisposed = false;
                    ServiceProvider? provider = null;
                    PresenceSwitchTimingCapture? presenceTiming = null;
                    try
                    {
                        presenceTiming = PresenceSwitchTimingCapture.Create(
                            Environment.GetEnvironmentVariable("KORA_PRESENCE_TIMING"), Console.Out);
#if DEBUG
                        using var dispatchTiming = ModelDispatchTimingCapture.Start(
                            Environment.GetEnvironmentVariable("KORA_MODEL_DISPATCH_TIMING"));
#endif
                        var paths = new ApplicationDataPaths(coordinator.BuildIdentity.IsDebug);
                        var fileHealth = new FileEvidenceHealth();
                        startupTimings.Mark(StartupPhase.OwnerPreparation);
                        var fileLogger = DailyFileLoggerFactory.Create(paths, fileHealth);
                        startupTimings.Mark(StartupPhase.FileLoggerCreation);
                        Log.Logger = fileLogger;
                        var services = new ServiceCollection();
                        ConfigureServices(services, paths, fileLogger, fileHealth, ownershipBridge, coordinator,
#if DEBUG
                            () => new WindowsPowerShellSetupService(coordinator.DebugRecovery),
                            () => new WindowsOllamaSetupService(coordinator.DebugRecovery),
#else
                            static () => new WindowsPowerShellSetupService(),
                            static () => new WindowsOllamaSetupService(),
#endif
                            startupTimings);
                        // Preparation is complete by now; joining observes any failure instead of leaving it unobserved.
                        storagePreparation.GetAwaiter().GetResult();
                        startupTimings.Mark(StartupPhase.ServiceRegistration);
                        provider = services.BuildServiceProvider();
                        startupTimings.Mark(StartupPhase.ServiceProviderConstruction);
                        App.Services = provider;
                        App.AppliesStartupPresentation = ManualStartupPresentationController.AppliesToLaunch(args);
                        var startupLogger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Kora.Desktop");
                        startupTimings.Mark(StartupPhase.LoggerFactoryInitialization);
                        using (var startup = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
                            HostActivityLayer.Desktop, HostOperation.Startup))
                        {
                            var auditConfiguration = provider.GetRequiredService<AuditRetentionConfigurationService>();
                            try { auditConfiguration.Observe(); }
                            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
                            {
                                auditConfiguration.HoldUnavailable();
                                throw new AuditRetentionUnavailableException(exception);
                            }
                            startupTimings.Mark(StartupPhase.AuditRetentionPreparation);
                            var diagnosticConfiguration = provider.GetRequiredService<DiagnosticRetentionConfigurationService>();
                            WritePreviousOwnerRecoveryAudit(provider, startup.Request.RequestId.Value,
                                coordinator.PreviousOwnerRecovery);
                            try { diagnosticConfiguration.Observe(); }
                            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
                            {
                                diagnosticConfiguration.HoldUnavailable();
                                DesktopLog.Error(startupLogger, exception, "Reading SQLite diagnostic retention before startup evidence");
                            }
                            startupTimings.Mark(StartupPhase.DiagnosticRetentionPreparation);
                            DesktopLog.Information(startupLogger, "Starting Kora desktop host");
                            startupTimings.WriteTo(startupLogger);
                            // Unconfirmed earlier work is recorded as interrupted or unknown, never replayed.
                            Task.Run(() => provider.GetRequiredService<DurableHostRecovery>()
                                .RecoverAsync(CancellationToken.None)).GetAwaiter().GetResult();
                            startupTimings.Mark(StartupPhase.DurableHostRecovery);
                            provider.GetRequiredService<SessionRetentionConfigurationService>().Observe();
                            startupTimings.Mark(StartupPhase.SessionRetentionPreparation);
                            provider.GetRequiredService<ArtifactCatalogueReloadService>().Start();
                            startupTimings.Mark(StartupPhase.ArtifactCatalogueStart);
                            App.StartupTimings = startupTimings;
                            // Retention prunes history-sized data, so it starts after the window is shown.
                            App.StartupRetention = CreateStartupRetention(provider, auditConfiguration, startupLogger);
                            startup.Complete(HostOperationOutcome.Completed);
                        }
#if DEBUG
                        if (settingOverrides.HasSettings)
                        {
                            try
                            {
                                settingOverrides.SaveAsync(provider.GetRequiredService<IAppearancePreferences>(),
                                    provider.GetRequiredService<AppearanceConfigurationService>(),
                                    provider.GetRequiredService<AuditedPreferenceWriter>(), coordinator.CanSaveStartupSettings)
                                    .GetAwaiter().GetResult();
                            }
                            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                or InvalidDataException or InvalidOperationException)
                            {
                                throw new SettingOverrideArguments.SaveException(exception);
                            }
                        }
#endif
                        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
                        safelyDisposed = true;
                    }
                    catch (Exception exception)
                    {
                        failure = ExceptionDispatchInfo.Capture(exception);
                        Log.Fatal("Kora terminated unexpectedly. BootstrapDiagnostic: {BootstrapDiagnostic}; ExceptionType: {ExceptionType}.",
                            true, exception.GetType().FullName);
                        WindowsInstanceCoordinator.ReportStartupFailure(exception switch
                        {
#if DEBUG
                            SettingOverrideArguments.SaveException => exception.Message,
#endif
                            AuditRetentionUnavailableException => "Audit retention is unconfirmed; required new audit and authority writes are held. Inspect device-local audit preference and required audit/intent receipts before explicit repair and restart; no fallback policy or automatic replay.",
                            _ => "Kora could not complete durable host startup or execution. No automatic task replay is permitted.",
                        });
                    }
                    finally
                    {
                        try { presenceTiming?.Dispose(); }
                        catch (Exception exception)
                        {
                            safelyDisposed = false;
                            failure ??= ExceptionDispatchInfo.Capture(exception);
                            Log.Error("Presence phase timing capture failed; trial output is incomplete. BootstrapDiagnostic: {BootstrapDiagnostic}; ExceptionType: {ExceptionType}.",
                                true, exception.GetType().FullName);
                        }
                        try
                        {
                            if (provider is not null)
                            {
                                // Avalonia leaves its synchronization context installed after the UI loop exits.
                                Task.Run(() => DisposeServicesAsync(provider)).GetAwaiter().GetResult();
                            }
                        }
                        catch (Exception exception)
                        {
                            safelyDisposed = false;
                            failure ??= ExceptionDispatchInfo.Capture(exception);
                            Log.Error("Kora service shutdown failed; clean ownership release is not verified. BootstrapDiagnostic: {BootstrapDiagnostic}; ExceptionType: {ExceptionType}.",
                                true, exception.GetType().FullName);
                        }

                        ownershipBridge.UnbindCallbacks();
                        provider = null;
                        App.Services = null!;
                        App.StartupRetention = null;
                        App.StartupTimings = null;

                        try
                        {
                            Log.CloseAndFlush();
                        }
                        catch (Exception exception)
                        {
                            safelyDisposed = false;
                            failure ??= ExceptionDispatchInfo.Capture(exception);
                        }

                        try
                        {
                            coordinator.CompleteHostExit(safelyDisposed);
                        }
                        catch (Exception exception)
                        {
                            failure ??= ExceptionDispatchInfo.Capture(exception);
                            WindowsInstanceCoordinator.ReportStartupFailure(
                                "Kora could not finish its instance handover. No clean ownership release is confirmed. Check the owned process before a new launch.");
                        }
                    }
                }
            }
        }
        catch (Exception exception)
        {
            // Coordinator disposal must not replace an earlier host/teardown failure.
            failure ??= ExceptionDispatchInfo.Capture(exception);
        }

        failure?.Throw();
        return exitCode;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static EvidenceCutoverRecoveryReceipt RecoverEvidenceCutover()
    {
        using var coordinator = new WindowsInstanceCoordinator(new DesktopInstanceOwnershipBridge());
        if (!coordinator.EnterEvidenceCutoverRecovery())
        {
            throw new EvidenceCutoverRecoveryAdmissionException(coordinator.RecoveryAdmissionFailure, coordinator.FailureReason);
        }
        using var recovery = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Desktop, HostOperation.Recovery);
        using var store = new WindowsSegmentedEvidenceSink(new ApplicationDataPaths(coordinator.BuildIdentity.IsDebug));
        var receipt = store.RecoverInterruptedFirstCutover(coordinator.RequireEvidenceCutoverRecoveryAuthority,
            CancellationToken.None);
        recovery.Complete(HostOperationOutcome.Completed);
        return receipt;
    }

    // Earlier external work that cannot be confirmed is recorded, not replayed or treated as finished.
    private static void WritePreviousOwnerRecoveryAudit(ServiceProvider provider, Guid requestId,
        PreviousOwnerRecovery recovery)
    {
        if (recovery == PreviousOwnerRecovery.None) { return; }
        var stopped = recovery == PreviousOwnerRecovery.ExternalWorkStopped;
        provider.GetRequiredService<ISecurityAuditLog>().Write(new SecurityAuditEvent(requestId,
            SecurityAuditCategory.ApplicationExecution, "instance.recovery",
            stopped ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Unknown,
            SecurityAuditInitiator.System, "application.current",
            reasonCode: stopped ? "dead-owner-no-external-work" : "previous-external-work-unverified"));
    }

    private static DeferredStartupRetention CreateStartupRetention(ServiceProvider provider,
        AuditRetentionConfigurationService auditConfiguration, Microsoft.Extensions.Logging.ILogger startupLogger) =>
        new([
            (DeferredStartupRetentionStep.Sessions, token => provider.GetRequiredService<WindowsSqliteHostInteractionStore>()
                .ApplyRetentionAsync(() => provider.GetRequiredService<SessionRetentionConfigurationService>().Available,
                    static (_, _) => ValueTask.CompletedTask, token).AsTask()),
            (DeferredStartupRetentionStep.Diagnostics, token => provider.GetRequiredService<WindowsSqliteDiagnosticRetention>()
                .RunAsync(token).AsTask()),
            (DeferredStartupRetentionStep.Audit, async token =>
            {
                var auditObservation = auditConfiguration.GetObservation();
                var auditRetention = await provider.GetRequiredService<WindowsSqliteHostInteractionStore>()
                    .PruneAuditPrefixAsync(() => auditConfiguration.IsCurrentObservation(auditObservation), token).ConfigureAwait(false);
                DesktopLog.AuditRetentionCompleted(startupLogger, auditRetention.Removed,
                    auditRetention.HasDueBacklog, auditRetention.ReferenceHeld);
            }),
            (DeferredStartupRetentionStep.EvidencePreparation, token => provider.GetRequiredService<WindowsSegmentedEvidenceSink>()
                .PrepareHistoryAsync(token)),
        ], provider.GetRequiredService<ILogger<DeferredStartupRetention>>());

    private static async Task DisposeServicesAsync(ServiceProvider provider)
    {
        using var shutdown = HostActivity.BeginOperation(HostActivityLayer.Desktop, HostOperation.Recovery);
        try
        {
            await provider.GetRequiredService<AutomationScheduler>().StopAsync().ConfigureAwait(false);
            await provider.GetRequiredService<ProviderCatalogueRefreshService>().StopAsync(CancellationToken.None).ConfigureAwait(false);
            // Retention uses services owned by the provider, so cancel and join it before disposing them.
            if (App.StartupRetention is { } startupRetention) { await startupRetention.DisposeAsync().ConfigureAwait(false); }
#pragma warning disable VSTHRD003 // Join the desktop owner's thread-pool preference reads after its synchronous privacy revocation.
            await App.DetailPreferenceQuiescence.ConfigureAwait(false);
            await App.GlobalPttQuiescence.ConfigureAwait(false);
            await App.KnowledgeSourceQuiescence.ConfigureAwait(false);
            await (App.WakeWordStartupCheck ?? Task.CompletedTask).ConfigureAwait(false);
#pragma warning restore VSTHRD003
            await provider.DisposeAsync();
            shutdown.Complete(HostOperationOutcome.Completed);
        }
        catch
        {
            shutdown.Complete(HostOperationOutcome.Failed);
            throw;
        }
    }

    internal static void ConfigureServices(
        IServiceCollection services,
        IApplicationDataPaths paths,
        Serilog.Core.Logger fileLogger,
        FileEvidenceHealth fileHealth,
        DesktopInstanceOwnershipBridge ownershipBridge,
        IInstanceLifecycleController coordinator,
        Func<WindowsPowerShellSetupService> createPowerShellSetup,
        Func<ILocalModelSetup> createLocalModelSetup,
        StartupPhaseTimings? startupTimings = null)
    {
        ArgumentNullException.ThrowIfNull(createPowerShellSetup);
        ArgumentNullException.ThrowIfNull(createLocalModelSetup);
        var installerShutdown = coordinator as IWindowsInstallerShutdownHost
            ?? throw new InvalidOperationException("The Windows installer lifecycle owner is unavailable.");
        var diagnosticPolicy = new DiagnosticRetentionPolicy();
        var auditPolicy = new AuditRetentionPolicy();
        var sessionPolicy = new SessionRetentionPolicy();
        sessionPolicy.Activate(new LocalSessionRetentionPreferences(paths).Load() ?? SessionRetentionSettings.Default);
        services.AddSingleton(_ =>
        {
            var evidence = new WindowsSegmentedEvidenceSink(paths,
                diagnosticPolicy: diagnosticPolicy, auditPolicy: auditPolicy);
            try { evidence.Initialize(); return evidence; }
            catch { evidence.Dispose(); throw; }
        });
        startupTimings?.Mark(StartupPhase.ServicePreferences);
        var tasks = new WindowsSqliteHostTaskStore(paths);
        Task.Run(() => tasks.InitializeAsync(CancellationToken.None).AsTask()).GetAwaiter().GetResult();
        startupTimings?.Mark(StartupPhase.TaskStoreInitialization);
        var interactions = new WindowsSqliteHostInteractionStore(paths, tasks, auditPolicy: auditPolicy, sessionRetentionPolicy: sessionPolicy);
        var providerProfiles = new LocalProviderProfilePreferences(paths);
        interactions.BindProviderProfilePreferences(providerProfiles);
        services.AddSingleton<Kora.Core.Providers.IProviderProfilePreferences>(providerProfiles);
        var sessionPermissionDefaults = new SessionPermissionDefaultPreferences(paths);
        _ = sessionPermissionDefaults.Load();
        interactions.BindSessionPermissionDefault(sessionPermissionDefaults.Load);
        services.AddSingleton(sessionPermissionDefaults);
        services.AddSingleton(new LocalModelReplySizePreferences(paths));
        Task.Run(() => interactions.InitializeAsync(CancellationToken.None).AsTask()).GetAwaiter().GetResult();
        startupTimings?.Mark(StartupPhase.InteractionStoreInitialization);
        services.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.SetMinimumLevel(LogLevel.Debug);
        });
        var fileSink = new FileEvidenceSink(fileLogger, fileHealth);
        services.AddSingleton<ILoggerProvider>(provider => new EvidenceLoggerProvider(
            [fileSink, provider.GetRequiredService<WindowsSegmentedEvidenceSink>()],
            fileSink, bufferDiagnostics: true, requiredOrdinaryCopy: fileSink));
        services.AddSingleton(ownershipBridge);
        services.AddSingleton<IInstanceHostCallbacks>(ownershipBridge);
        services.AddSingleton<IInstanceLifecycleController>(coordinator);
        services.AddSingleton(installerShutdown);
        services.AddSingleton<BuiltInCommandCatalog>();
        services.AddSingleton<BuiltInCommandRouter>();
        services.AddSingleton<IArtifactDirectoryPreferences>(provider =>
            new LocalArtifactDirectoryPreferences(provider.GetRequiredService<IPreferenceStore>(),
                ArtifactDirectorySettings.DefaultDirectories(paths.RoamingRoot,
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))));
        services.AddSingleton<ArtifactDirectoryConfigurationService>();
        services.AddSingleton<ArtifactUsePreferences>();
        services.AddSingleton<IArtifactUsePolicy>(provider => provider.GetRequiredService<ArtifactUsePreferences>());
        services.AddSingleton<McpCapabilityPreferences>();
        services.AddSingleton<Kora.Application.Mcp.KoraMcpServer>();
        services.AddSingleton<WindowsCustomizationStore>();
        services.AddSingleton<IArtifactLocationProbe>(provider => provider.GetRequiredService<WindowsCustomizationStore>());
        services.AddSingleton<Kora.Core.Customizations.ICustomizationStore>(provider => provider.GetRequiredService<WindowsCustomizationStore>());
        services.AddSingleton<Kora.Core.Customizations.ICustomizationMetadataStore>(provider => provider.GetRequiredService<WindowsCustomizationStore>());
        services.AddSingleton<Kora.Application.Tools.CustomizationDiscoveryService>();
        services.AddSingleton<Kora.Application.Definitions.CustomizationManagementService>();
        services.AddSingleton<Kora.Application.Definitions.CustomizationAuthoringService>();
        services.AddSingleton<McpServerConfigurationService>();
        services.AddSingleton<Kora.Windows.Mcp.WindowsMcpLaunchAuthority>();
        services.AddSingleton<Kora.Core.Mcp.IMcpConnectionBroker>(provider =>
        {
            var configuration = provider.GetRequiredService<McpServerConfigurationService>();
            return new Kora.Windows.Mcp.WindowsMcpConnectionBroker(
                provider.GetRequiredService<Kora.Windows.Mcp.WindowsMcpLaunchAuthority>(), paths,
                provider.GetRequiredService<ISecurityAuditLog>(), () => configuration.Load()
                    .Where(server => server.IsIncluded && server.IsHttps)
                    .Select(server => (server.Id, configuration.SourceControlRevision(server.Id))));
        });
        services.AddSingleton(new Kora.Application.Mcp.McpReadOnlyPolicy([]));
        services.AddSingleton<Kora.Application.Definitions.InstructionRevisionCatalogue>();
        services.AddKeyedSingleton<Kora.Application.Definitions.InstructionRevisionCatalogue>(ArtifactKind.Prompt,
            (provider, _) => new(paths, ArtifactKind.Prompt));
        services.AddSingleton(provider =>
        {
            var embedded = EmbeddedArtifactCatalogue.Load();
            var additionalDirectories = provider.GetRequiredService<IArtifactDirectoryPreferences>().Load();
            var discovery = new WindowsDiskArtifactDiscovery(paths, additionalDirectories,
                provider.GetRequiredService<WindowsOwnedInstructionStore>(), ownedPrompts:
                provider.GetRequiredKeyedService<WindowsOwnedInstructionStore>(ArtifactKind.Prompt));
            var disk = discovery.Load();
            if (discovery.SkippedFiles > 0)
            {
                ArtifactCatalogueReloadService.ArtifactFilesSkipped(
                    provider.GetRequiredService<ILogger<ArtifactCatalogueReloadService>>(), discovery.SkippedFiles);
            }
            provider.GetRequiredService<ArtifactUsePreferences>().Reconcile(disk);
            var reconciled = provider.GetRequiredService<Kora.Application.Definitions.InstructionRevisionCatalogue>()
                .Reconcile([.. embedded.Artifacts, .. disk]);
            return new ArtifactCatalogue(provider.GetRequiredKeyedService<Kora.Application.Definitions.InstructionRevisionCatalogue>(ArtifactKind.Prompt)
                .Reconcile(reconciled), provider.GetRequiredService<IArtifactUsePolicy>());
        });
        services.AddSingleton<ArtifactCommandRouter>();
        services.AddSingleton(provider => new ArtifactCatalogueReloadService(
            provider.GetRequiredService<ArtifactCatalogue>(), paths,
            provider.GetRequiredService<IArtifactDirectoryPreferences>(),
            provider.GetRequiredService<ArtifactDirectoryConfigurationService>(),
            provider.GetRequiredService<McpServerConfigurationService>(),
            provider.GetRequiredService<ILogger<ArtifactCatalogueReloadService>>(),
            provider.GetRequiredService<Kora.Application.Definitions.InstructionRevisionCatalogue>(),
            provider.GetRequiredService<WindowsOwnedInstructionStore>(), promptRevisions:
            provider.GetRequiredKeyedService<Kora.Application.Definitions.InstructionRevisionCatalogue>(ArtifactKind.Prompt),
            ownedPrompts: provider.GetRequiredKeyedService<WindowsOwnedInstructionStore>(ArtifactKind.Prompt),
            use: provider.GetRequiredService<ArtifactUsePreferences>()));
        services.AddSingleton<WindowsOwnedInstructionStore>();
        services.AddKeyedSingleton<WindowsOwnedInstructionStore>(ArtifactKind.Prompt, (provider, _) => new(paths, ArtifactKind.Prompt));
        services.AddSingleton<IOwnedInstructionStore>(provider => provider.GetRequiredService<WindowsOwnedInstructionStore>());
        services.AddSingleton<Kora.Application.Definitions.InstructionControlAdmission>();
        services.AddSingleton<Kora.Application.Definitions.OwnedInstructionEditorActions>();
        services.AddKeyedSingleton<Kora.Application.Definitions.OwnedInstructionEditorActions>(ArtifactKind.Prompt, (provider, _) => new(
            provider.GetRequiredKeyedService<WindowsOwnedInstructionStore>(ArtifactKind.Prompt),
            provider.GetRequiredService<Kora.Application.Definitions.InstructionControlAdmission>(),
            provider.GetRequiredKeyedService<Kora.Application.Definitions.InstructionRevisionCatalogue>(ArtifactKind.Prompt),
            provider.GetRequiredService<ArtifactCatalogue>(), provider.GetRequiredService<ISecurityAuditLog>(),
            provider.GetRequiredService<BuiltInCommandRouter>(), ArtifactKind.Prompt));
        services.AddSingleton<IApplicationDataPaths>(paths);
        services.AddSingleton(diagnosticPolicy);
        services.AddSingleton(auditPolicy);
        services.AddSingleton(sessionPolicy);
        services.AddSingleton<WindowsSqliteDiagnosticRetention>();
        services.AddSingleton<IHostTaskStore>(tasks);
        services.AddSingleton(interactions);
        services.AddSingleton<IHostInteractionStore>(interactions);
        services.AddSingleton<Kora.Core.Storage.ISessionPermissionStore>(interactions);
        services.AddSingleton<IExactGrantStore>(interactions);
        services.AddSingleton<Kora.Core.Storage.IFileAccessRuleStore>(interactions);
        services.AddSingleton<Kora.Core.Authorization.FileAccess.IFileAccessBroker>(provider =>
            new Kora.Windows.ScriptFileAccess.WindowsFileAccessBroker(provider.GetRequiredService<IApplicationDataPaths>()));
        services.AddSingleton<Kora.ScriptFileAccess.NativeFileAccessPrompt>();
        services.AddSingleton<Kora.Core.Authorization.FileAccess.IFileAccessFolderPicker>(provider =>
        {
            var prompt = provider.GetRequiredService<Kora.ScriptFileAccess.NativeFileAccessPrompt>();
            return new Kora.ScriptFileAccess.FileAccessFolderPicker(() => prompt.CurrentWindow
                ?? (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)
                    ?.Windows.FirstOrDefault(window => window.IsActive));
        });
        // No contained user-script worker is qualified, so no run can register and no card can appear yet.
        services.AddSingleton(provider => new Kora.Application.Interaction.FileAccess.ScriptFileAccessService(
            provider.GetRequiredService<Kora.Core.Storage.IFileAccessRuleStore>(),
            provider.GetRequiredService<Kora.Core.Authorization.FileAccess.IFileAccessBroker>(),
            provider.GetRequiredService<Kora.Core.Authorization.FileAccess.IFileAccessFolderPicker>(),
            provider.GetRequiredService<Kora.ScriptFileAccess.NativeFileAccessPrompt>(), TimeProvider.System,
            static () => false, provider.GetRequiredService<ILogger<Kora.Application.Interaction.FileAccess.ScriptFileAccessService>>()));
        services.AddSingleton<Kora.Application.Interaction.FileAccess.FileAccessControlAdmission>();
        services.AddSingleton(provider => new Kora.Application.Interaction.FileAccessManagement(
            provider.GetRequiredService<Kora.Application.Interaction.FileAccess.FileAccessControlAdmission>(),
            provider.GetRequiredService<Kora.Core.Authorization.FileAccess.IFileAccessBroker>(),
            provider.GetRequiredService<Kora.Core.Authorization.FileAccess.IFileAccessFolderPicker>()));
        services.AddSingleton<Kora.Application.Interaction.HostAuthorizationService>();
        services.AddSingleton<Kora.Application.Interaction.ExactGrantControlAdmission>();
        services.AddSingleton<ISessionWorkspaceStore>(interactions);
        services.AddSingleton<ISessionConversationStore>(interactions);
        services.AddSingleton<ISessionRetentionStore>(interactions);
        services.AddSingleton<SessionRetentionService>();
        services.AddSingleton<ISharedSkillSessionStore>(interactions);
        services.AddSingleton<IInstructionControlSessionStore>(interactions);
        services.AddSingleton<ISessionRoutingControlStore>(interactions);
        services.AddSingleton<Kora.Application.Hosting.SessionRouting.SessionRoutingControlAdmission>();
        services.AddSingleton<Kora.Core.Conversation.SessionRouting.ISessionRelatednessMatcher,
            Kora.Application.Hosting.SessionRouting.LocalSessionRelatednessMatcher>();
        services.AddSingleton<ISharedSkillSourceReader, WindowsProfileSkillReader>();
        services.AddSingleton<LocalSharedSkillPreferences>();
        services.AddSingleton<SharedSkillAdmission>();
        services.AddSingleton<SharedSkillDiscoveryService>();
        services.AddSingleton<SharedSkillUseAdmission>();
        services.AddSingleton<SharedSkillInvocationWorkflow>();
        services.AddSingleton<IAudioControlSessionStore>(interactions);
        services.AddSingleton<IDiagnosticRetentionSessionStore>(interactions);
        services.AddSingleton<DiagnosticRetentionAdmission>();
        services.AddSingleton<IAuditRetentionSessionStore>(interactions);
        services.AddSingleton<AuditRetentionAdmission>();
        services.AddSingleton<IManualCallControlStore>(interactions);
        services.AddSingleton<Kora.Application.Communication.ManualCallControl>();
        services.AddSingleton<IMaintenanceControlSessionStore>(interactions);
        services.AddSingleton<ILogonStartupSessionStore>(interactions);
        services.AddSingleton<ILogonStartupRegistration, Kora.Windows.Startup.WindowsLogonStartupRegistration>();
        services.AddSingleton<ILogonStartupPreferences>(provider =>
            new LocalLogonStartupPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<LogonStartupAdmission>();
        services.AddSingleton<LogonStartupConfigurationService>();
        services.AddSingleton<IStartupPresentationPreferences>(provider =>
            new LocalStartupPresentationPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<StartupPresentationConfigurationService>();
        services.AddSingleton<MaintenanceCommands>();
        services.AddSingleton<IApplicationMaintenance>(provider => provider.GetRequiredService<MaintenanceCommands>());
        services.AddSingleton<IApplicationMaintenanceMcp>(provider => provider.GetRequiredService<MaintenanceCommands>());
        services.AddSingleton<IMaintenancePreferences>(provider =>
            new LocalMaintenancePreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<Kora.Tools.Application.ApplicationCheckForUpdates>();
        services.AddSingleton<Kora.Tools.Application.ApplicationUpgrade>();
        services.AddSingleton<Kora.Application.Voice.AudioControlAdmission>();
        services.AddSingleton<Kora.Application.Voice.BoundedAudioOutputCatalog>();
        services.AddSingleton<OutputDeviceConfigurationService>();
        services.AddSingleton<ResponseModeConfigurationService>();
        services.AddSingleton<Kora.Core.Presentation.IDetailPresentationPreferences>(provider =>
            new LocalDetailPresentationPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<DetailPresentationConfigurationService>();
        services.AddSingleton<Kora.Core.Presentation.IMarkdownDisplayPreferences>(provider =>
            new LocalMarkdownDisplayPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<MarkdownDisplayConfigurationService>();
        services.AddSingleton<ProviderModeConfigurationService>();
        ProviderProfileComposition.Configure(services);
        services.AddSingleton<IModelProviderModePreferences>(provider =>
            new LocalModelProviderModePreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<Kora.Core.Network.IPreapprovedUriPreferences>(provider =>
            new LocalPreapprovedUriPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<PreapprovedUriConfigurationService>();
        services.AddSingleton<Kora.Application.Interaction.PermissionGrantManagementService>();
        services.AddSingleton<Kora.Core.Network.IPreapprovedUriConfiguration>(provider =>
            provider.GetRequiredService<PreapprovedUriConfigurationService>());
        services.AddSingleton<Kora.Tools.Network.PreapprovedUriList>();
        services.AddSingleton<Kora.Tools.Network.PreapprovedUriAdd>();
        services.AddSingleton<Kora.Tools.Network.PreapprovedUriRemove>();
        services.AddSingleton<Kora.Tools.Network.PreapprovedUriClear>();
        services.AddSingleton<Kora.Core.Network.IWebPageTransport, Kora.Windows.Network.WindowsWebPageTransport>();
        services.AddSingleton<Kora.Tools.Network.WebPageGet>();
        services.AddSingleton<Kora.Tools.Network.WebResultSummarize>();
        services.AddSingleton(Kora.Application.Context.LocalSourceUsePolicy.Instance);
        services.AddSingleton<Kora.Core.Network.IWebResultModelUsePolicy>(provider =>
            provider.GetRequiredService<Kora.Application.Context.LocalSourceUsePolicy>());
        services.AddSingleton<Kora.Application.Network.IWebSummaryModelExecution, Kora.Application.Network.WebSummaryModelExecution>();
        services.AddSingleton<Kora.Application.Network.WebSummaryWorkflow>();
        ExternalBrowserComposition.Configure(services);
        services.AddSingleton<InCallFeedbackConfigurationService>();
        services.AddSingleton<IInCallFeedbackPreferences>(provider =>
            new LocalInCallFeedbackPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<SpeechTextConfigurationService>();
        services.AddSingleton<LocalCallVoiceActivationVoiceEnablementPreferences>(provider =>
            new(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<IConversationalReplyPreferences>(provider =>
            new AutomaticVoiceReplyPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<ConversationalReplyConfigurationService>();
        services.AddSingleton<SpokenSendReplyConfigurationService>(provider =>
            new(provider.GetRequiredService<ConversationalReplyConfigurationService>()));
        services.AddSingleton<LocalPromptSubmissionPreferences>(provider =>
            new LocalPromptSubmissionPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<PromptSubmissionConfigurationService>();
        services.AddSingleton<LocalRoutingAdvicePreferences>(provider =>
            new LocalRoutingAdvicePreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<RoutingAdviceConfigurationService>();
        services.AddSingleton<LocalVoiceRoutingPreferences>(provider =>
            new LocalVoiceRoutingPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<VoiceRoutingConfigurationService>();
        services.AddSingleton<IConversationExecutionPreferences>(provider =>
            new LocalConversationExecutionPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton(provider =>
        {
            var configuration = ActivatorUtilities.CreateInstance<ConversationExecutionConfigurationService>(provider);
            try { configuration.Observe(); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                ApplicationLog.Error(provider.GetRequiredService<ILogger<ConversationExecutionConfigurationService>>(),
                    exception, "Reading ordinary conversation execution maximum");
            }
            return configuration;
        });
        services.AddSingleton<DesktopSessionWorkspaceAccess>();
        services.AddSingleton<ISessionWorkspaceAccess>(provider => provider.GetRequiredService<DesktopSessionWorkspaceAccess>());
        services.AddSingleton<SessionWorkspaceService>();
        services.AddSingleton<ILocalContextTaskStore>(interactions);
        services.AddSingleton<LocalContextTurnWorkflow>();
        services.AddSingleton<IModelContextRunner>(provider => provider.GetRequiredService<LocalContextTurnWorkflow>());
        RemainingWorkManagementComposition.Configure(services);
        services.AddSingleton<ISessionQueueStore>(interactions);
        services.AddSingleton<ISessionWorkStore>(interactions);
        services.AddSingleton<Kora.Core.Memory.IMemoryStore>(interactions);
        services.AddSingleton<Kora.Core.Storage.ISessionScreenshotStore>(interactions);
        services.AddSingleton<Kora.Application.Hosting.SessionScreenshotReader>();
        services.AddSingleton<Kora.Application.Memory.MemoryManagementService>();
        services.AddSingleton<Kora.Application.Interaction.ILocalEventSource, Kora.Application.Interaction.AuthorityLocalEventSource>();
        services.AddSingleton<Kora.Application.Interaction.ILocalEventStateStore, Kora.Application.Interaction.LocalEventStateStore>();
        services.AddSingleton<Kora.Application.Interaction.LocalEventBroker>();
        services.AddSingleton(new SessionQueueLimits());
        services.AddSingleton<IDeterministicVersionQueueAction, DeterministicVersionQueueAction>();
        services.AddSingleton(provider => new SessionQueueService(
            provider.GetRequiredService<ISessionQueueStore>(), provider.GetRequiredService<ISessionWorkspaceStore>(),
            provider.GetRequiredService<HostTaskCoordinator>(), provider.GetRequiredService<ISessionWorkspaceAccess>(),
            provider.GetRequiredService<IDeterministicVersionQueueAction>(), provider.GetRequiredService<SessionQueueLimits>(),
            provider.GetRequiredService<ILogger<SessionQueueService>>(),
            configuration: provider.GetRequiredService<SessionQueueConfigurationService>()));
        services.AddSingleton(TimeProvider.System);
        services.AddAutomationScheduling();
        services.AddKeyedSingleton("release-metadata", (_, _) => new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseDefaultCredentials = false,
            AutomaticDecompression = System.Net.DecompressionMethods.None,
        })
        { Timeout = Timeout.InfiniteTimeSpan });
        services.AddSingleton<IReleaseMetadataClient>(provider => new GitHubReleaseMetadataClient(
            provider.GetRequiredKeyedService<HttpClient>("release-metadata"),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<GitHubReleaseMetadataClient>>()));
        services.AddKeyedSingleton("github-issue-lookup", (_, _) => new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseDefaultCredentials = false,
            AutomaticDecompression = System.Net.DecompressionMethods.None,
        })
        { Timeout = Timeout.InfiniteTimeSpan });
        services.AddSingleton<IGitHubIssueLookup>(provider => new GitHubIssueLookup(
            provider.GetRequiredKeyedService<HttpClient>("github-issue-lookup")));
        services.AddSingleton<GitHubIssueReportWorkflow>();
        services.AddSingleton<ICanonicalReleasePageOpener, WindowsReleasePageOpener>();
        services.AddSingleton<IReleaseInstallerDownloader>(provider => new ReleaseInstallerDownloader(
            provider.GetRequiredKeyedService<HttpClient>("release-metadata"), paths));
        services.AddSingleton<IReleaseInstallerLauncher, WindowsReleaseInstallerLauncher>();
        services.AddSingleton(provider =>
        {
            var maintenance = new MaintenanceViewModel(
            provider.GetRequiredService<IReleaseMetadataClient>(), provider.GetRequiredService<IApplicationInfo>(),
            System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture switch
            {
                System.Runtime.InteropServices.Architecture.X64 => ReleaseArchitecture.X64,
                System.Runtime.InteropServices.Architecture.X86 => ReleaseArchitecture.X86,
                _ => ReleaseArchitecture.Unsupported,
            },
            provider.GetRequiredService<ICanonicalReleasePageOpener>(), provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<IUiDispatcher>(), provider.GetRequiredService<ISecurityAuditLog>(),
            provider.GetRequiredService<ILogger<MaintenanceViewModel>>(),
            preferences: provider.GetRequiredService<IMaintenancePreferences>());
            maintenance.BindUpgradeServices(provider.GetRequiredService<IReleaseInstallerDownloader>(),
                provider.GetRequiredService<IReleaseInstallerLauncher>());
            return maintenance;
        });
        services.AddSingleton<Kora.Application.Interaction.HostQuestionService>();
        services.AddSingleton<Kora.Application.Interaction.HostQuestionReviewService>();
        services.AddSingleton<Kora.Application.Interaction.HostAuthorizationService>();
        services.AddSingleton<HostTaskCoordinator>();
        services.AddSingleton<DurableVersionQuery>();
        services.AddSingleton<IEvidenceReader>(provider => new WindowsEvidenceReader(
            new WindowsSegmentedEvidenceReader(provider.GetRequiredService<WindowsSegmentedEvidenceSink>(),
                provider.GetRequiredService<ILogger<WindowsSegmentedEvidenceReader>>()),
            new WindowsDailyEvidenceReader(paths), interactions));
        services.AddSingleton<IEvidenceQueryAccess, DesktopEvidenceAccess>();
        services.AddSingleton<DurableEvidenceQuery>();
        services.AddSingleton<DurableHostRecovery>();
        services.AddSingleton<IApplicationLogReader, LocalApplicationLogReader>();
        services.AddSingleton<IUserDocumentationProvider, EmbeddedUserDocumentationProvider>();
        services.AddSingleton<ISecurityAuditLog, LoggerSecurityAuditLog>();
        services.AddSingleton<IDependencyProbe, StorageDependencyProbe>();
        services.AddSingleton<IDependencyProbe, SqliteDependencyProbe>();
        services.AddSingleton(_ => createPowerShellSetup());
        services.AddSingleton<IPowerShellSetup>(provider =>
            provider.GetRequiredService<WindowsPowerShellSetupService>());
        services.AddSingleton<IDependencyProbe>(provider =>
            provider.GetRequiredService<WindowsPowerShellSetupService>());
        services.AddSingleton(provider => new CopilotCliSetupService(provider.GetRequiredService<CopilotRuntimeLocator>()
#if DEBUG
            , (coordinator as Kora.Windows.Coordination.WindowsInstanceCoordinator)?.DebugRecovery
#endif
            ));
        services.AddSingleton<ICopilotCliSetup>(provider => provider.GetRequiredService<CopilotCliSetupService>());
        services.AddSingleton<IDependencyProbe>(provider => provider.GetRequiredService<CopilotCliSetupService>());
        services.AddKeyedSingleton(
            "ollama-probe",
            (_, _) => new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
            }));
        services.AddSingleton<IDependencyProbe>(provider =>
            new LocalInferenceDependencyProbe(
                provider.GetRequiredKeyedService<HttpClient>("ollama-probe")));
        services.AddSingleton<IDependencyProbe, WindowsVoiceDependencyProbe>();
        services.AddSingleton<IDependencyProbe, WindowsTextToSpeechDependencyProbe>();
        services.AddSingleton<DependencyBootstrapper>();
        services.AddSingleton<Kora.Core.Tools.ICapabilityHostAccess, DesktopCapabilityHostAccess>();
        services.AddSingleton<Kora.Tools.Capabilities.CapabilitiesList>();
        services.AddSingleton<Kora.Tools.Capabilities.CapabilitiesGet>();
        services.AddSingleton<Kora.Tools.Application.ApplicationGetVersion>();
        services.AddSingleton<Kora.Tools.Readiness.ReadinessGet>();
        services.AddSingleton<Kora.Tools.Runtime.RecordedRuntimeObservation>();
        services.AddSingleton<Kora.Tools.Runtime.RuntimeList>();
        services.AddSingleton<Kora.Tools.Runtime.RuntimeGetStatus>();
        services.AddSingleton<Kora.Application.Tools.ReadOnlyCapabilityRegistry>();
        services.AddSingleton(provider => new ModelTurnHost(
            provider.GetRequiredService<ISessionWorkspaceStore>(),
            provider.GetRequiredService<ISessionWorkspaceAccess>(),
            provider.GetRequiredService<Kora.Core.Tools.ICapabilityHostAccess>(),
            provider.GetRequiredService<Kora.Application.Tools.ReadOnlyCapabilityRegistry>(),
            provider.GetRequiredService<ISecurityAuditLog>(),
            provider.GetRequiredService<ILogger<ModelTurnHost>>(),
            provider.GetRequiredService<TimeProvider>(),
            [
                new(ModelProviderSelection.OllamaCandidate, ModelQualificationGate.None, DateTimeOffset.MinValue, null),
                new(ModelProviderSelection.CopilotCandidate, ModelQualificationGate.None, DateTimeOffset.MinValue,
                    new CopilotModelTurnAdapter(provider.GetRequiredService<CopilotSdkTurnRuntime>(),
                        provider.GetRequiredService<HostedTransmissionReviewService>(),
                        provider.GetRequiredService<TimeProvider>(),
                        provider.GetRequiredService<ILogger<BoundedModelTurnAdapter>>())),
            ],
            provider.GetRequiredService<ProviderModeConfigurationService>(),
            provider.GetRequiredService<ProviderProfileConfigurationService>(),
            provider.GetRequiredService<ISessionProviderProfileStore>(),
            provider.GetRequiredService<HostedModelProviderFactory>(),
            provider.GetRequiredService<HostedTransmissionReviewService>(),
            conversationExecution: provider.GetRequiredService<ConversationExecutionConfigurationService>(),
            capabilities: provider.GetRequiredService<McpCapabilityPreferences>(),
            builtInMcp: provider.GetRequiredService<Kora.Application.Mcp.KoraMcpServer>(),
            maintenance: provider.GetRequiredService<IApplicationMaintenanceMcp>(),
            screenTools: provider.GetRequiredService<Kora.Application.Screen.ScreenToolWorkflow>(),
            sessionModels: provider.GetRequiredService<SessionProviderProfileConfigurationService>()));
        services.AddSingleton<IModelTurnAdmission>(provider => provider.GetRequiredService<ModelTurnHost>());
        services.AddSingleton<IModelTurnExecution>(provider => provider.GetRequiredService<ModelTurnHost>());
        services.AddSingleton<Kora.Application.Catalogues.NaturalLanguageActionMapper>();
        services.AddSingleton<Kora.Application.Configuration.ISessionProviderModeSource>(provider =>
            new DeferredSessionProviderModes(new(provider.GetRequiredService<ModelTurnHost>)));
        services.AddSingleton<SessionConversationService>();
        services.AddSingleton<Kora.Application.Tools.ConversationMetadataTool>();
        services.AddSingleton<Kora.Application.Network.ConversationWebPageTool>();
        services.AddSingleton<Kora.Application.Mcp.ConversationMcpTool>();
        services.AddSingleton<Kora.Application.Scripts.ScriptRunWorkflow>();
        services.AddSingleton<Kora.Application.Scripts.ConversationScriptTool>();
        services.AddSingleton<ScopedInstructionUseBroker>();
        services.AddSingleton<SessionInstructionScopeBroker>();
        services.AddSingleton<SessionInstructionScopeCommandService>();
        services.AddSingleton<SessionRequestCommandService>();
        services.AddSingleton<Kora.Core.Presentation.IDetailsOfferStore>(provider =>
            provider.GetRequiredService<Kora.Windows.Storage.WindowsSqliteHostInteractionStore>());
        services.AddSingleton<Kora.Application.Presentation.DetailsOfferService>();
        services.AddSingleton<SessionRetentionCommandService>();
        services.AddSingleton<SessionPermissionCommandService>();
        services.AddSingleton<SessionRetentionApplyService>();
        services.AddSingleton<ConversationSearchCommandService>();
        services.AddSingleton<SessionRemainingWorkCommandService>();
        services.AddSingleton<Kora.Application.Definitions.PromptConversationSubmission>();
        services.AddSingleton<ModelProviderHandoffWorkflow>();
        services.AddSingleton<VerifiedLocalHandoffOperation>();
        services.AddSingleton<ModelHandoffPresentation>();
        services.AddSingleton<ILocalModelSetup>(_ => createLocalModelSetup());
        services.AddSingleton<DependencySetupWorkflow>();
        services.AddSingleton(SpeechComponentCatalogue.Production);
        services.AddSingleton<ISpeechComponentFiles, WindowsSpeechComponentFiles>();
        services.AddSingleton<ISpeechComponentAcquisition>(_ => HttpSpeechComponentAcquisition.CreateDefault());
        services.AddSingleton<ISpeechComponentStore, WindowsSpeechComponentStore>();
        services.AddSingleton<ISpeechComponentRuntime, UnavailableSpeechComponentRuntime>();
        services.AddSingleton<SpeechComponentSetupService>();
        services.AddSingleton<IPreferenceStore, LocalPreferenceStore>();
        services.AddSingleton<IWorkbenchPlacementPreferences>(provider =>
            new LocalWorkbenchPlacementPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<IPlaybackVolumePreferences>(provider =>
            new LocalPlaybackVolumePreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<PlaybackVolumeConfigurationService>();
        services.AddSingleton<IWindowsSpeechRatePreferences>(provider =>
            new LocalWindowsSpeechRatePreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<WindowsSpeechRateConfigurationService>();
        services.AddSingleton<AudioPlaybackSettings>();
        services.AddSingleton<IDiagnosticRetentionPreferences>(provider =>
            new LocalDiagnosticRetentionPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<DiagnosticRetentionConfigurationService>();
        services.AddSingleton<ISessionQueuePreferences>(provider =>
            new LocalSessionQueuePreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton(provider =>
        {
            var configuration = ActivatorUtilities.CreateInstance<SessionQueueConfigurationService>(provider);
            try { configuration.Observe(); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                configuration.HoldUnavailable();
                ApplicationLog.Error(provider.GetRequiredService<ILogger<SessionQueueConfigurationService>>(),
                    exception, "Reading fixed local-version queue settings");
            }
            return configuration;
        });
        services.AddSingleton<ISessionRetentionPreferences>(provider =>
            new LocalSessionRetentionPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<SessionRetentionConfigurationService>();
        services.AddSingleton(provider => new LocalOrdinaryTurnDeadlinePreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<OrdinaryTurnDeadlineConfigurationService>();
        services.AddSingleton<ISessionRetentionPlannerReader>(provider =>
            new WindowsSqliteSessionRetentionPlannerReader(interactions, paths));
        services.AddSingleton<SessionRetentionPlannerService>();
        services.AddSingleton<IAuditRetentionPreferences>(provider =>
            new LocalAuditRetentionPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<AuditRetentionConfigurationService>();
        services.AddSingleton<IAuditRetentionImpactReader>(provider =>
            new WindowsSqliteAuditImpactReader(interactions, provider.GetRequiredService<WindowsSegmentedEvidenceSink>(), paths));
        services.AddSingleton<AuditImpactPreviewService>();
        services.AddSingleton<IDiagnosticRetentionImpactReader>(provider =>
            new WindowsSqliteDiagnosticImpactReader(provider.GetRequiredService<WindowsSegmentedEvidenceSink>(), paths));
        services.AddSingleton<DiagnosticImpactPreviewService>();
        services.AddSingleton<IModelExecutionPreferences>(provider =>
            new LocalModelExecutionPreferences(
                provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<IAssistantNamePreferences>(provider =>
            new LocalAssistantNamePreferences(
                provider.GetRequiredService<IPreferenceStore>(),
                provider.GetRequiredService<ILogger<LocalAssistantNamePreferences>>()));
        services.AddSingleton<IAppearancePreferences>(provider => new LocalAppearancePreferences(
                provider.GetRequiredService<IPreferenceStore>(),
                provider.GetRequiredService<ILogger<LocalAppearancePreferences>>()));
        services.AddSingleton<AppearanceConfigurationService>(provider =>
        {
            var configuration = new AppearanceConfigurationService(provider.GetRequiredService<IAppearancePreferences>(),
                provider.GetRequiredService<ISecurityAuditLog>(), provider.GetRequiredService<ILogger<AppearanceConfigurationService>>());
            configuration.ConfigureNativePresenceStartupDefault(
                PresenceRendererSelection.UseNative(Environment.GetEnvironmentVariable(PresenceRendererSelection.EnvironmentVariable)));
            return configuration;
        });
        services.AddSingleton<AuditedPreferenceWriter>();
        services.AddSingleton<ISpeechCatalog>(provider => provider.GetRequiredService<ITextToSpeechService>());
        services.AddSingleton<IAudioOutputDeviceCatalog>(provider => provider.GetRequiredService<ITextToSpeechService>());
        services.AddSingleton<ISpeechPlaybackService>(provider => provider.GetRequiredService<ITextToSpeechService>());
        services.AddSingleton<SpeechConfigurationService>();
        services.AddSingleton<AssistantNameConfigurationService>();
        services.AddSingleton<ITextToSpeechPreferences>(provider =>
            new LocalTextToSpeechPreferences(
                provider.GetRequiredService<IPreferenceStore>(),
                provider.GetRequiredService<ILogger<LocalTextToSpeechPreferences>>()));
        services.AddSingleton<IOptionalSpeechOfferPreferences>(provider =>
            new LocalOptionalSpeechOfferPreferences(
                provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<IAudioDevicePreferences>(provider =>
            new LocalAudioDevicePreferences(
                provider.GetRequiredService<IPreferenceStore>(),
                provider.GetRequiredService<ILogger<LocalAudioDevicePreferences>>()));
        services.AddSingleton<IResponseOutputPreferences>(provider =>
            new LocalResponseOutputPreferences(
                provider.GetRequiredService<IPreferenceStore>(),
                provider.GetRequiredService<ILogger<LocalResponseOutputPreferences>>()));
        services.AddSingleton<ISpeechTextPreferences>(provider =>
            new LocalSpeechTextPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<ICallAwarePreferences>(provider =>
            new LocalCallAwarePreferences(
                provider.GetRequiredService<IPreferenceStore>(),
                provider.GetRequiredService<ILogger<LocalCallAwarePreferences>>()));
        services.AddSingleton<IVoiceConsentPreferences>(provider =>
            new LocalVoiceConsentPreferences(
                provider.GetRequiredService<IPreferenceStore>(),
                provider.GetRequiredService<ILogger<LocalVoiceConsentPreferences>>()));
        services.AddSingleton<LocalCommunicationActivityPreferences>(provider =>
            new LocalCommunicationActivityPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<ICommunicationActivitySource, WindowsCommunicationsActivitySource>();
        services.AddSingleton<Kora.Application.Communication.CommunicationActivityCallStateService>();
        services.AddSingleton<CommunicationActivityConfigurationService>();
        services.AddSingleton<ICallStateService>(provider =>
            provider.GetRequiredService<Kora.Application.Communication.CommunicationActivityCallStateService>());
        services.AddSingleton<IMicrophoneAccessService, WindowsMicrophoneAccessService>();
        services.AddSingleton<IWindowsPrivacyObservationService, WindowsPrivacyObservationService>();
        VoiceInputComposition.Configure(services);
        services.AddSingleton<ISpeechInputPreferences>(provider =>
            new LocalSpeechInputPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<SpeechInputConfigurationService>();
        services.AddSingleton<IQuietHoursPreferences>(provider =>
            new LocalQuietHoursPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<QuietHoursConfigurationService>();
        services.AddSingleton<LocalForegroundPttPreferences>(provider =>
            new LocalForegroundPttPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<ForegroundPttConfigurationService>();
        services.AddSingleton<LocalGlobalPttPreferences>(provider =>
            new LocalGlobalPttPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<GlobalPttConfigurationService>();
        services.AddSingleton(new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(15),
        });
        services.AddSingleton<KokoroTextToSpeechProvider>();
        services.AddSingleton<WindowsTextToSpeechService>();
        services.AddSingleton<ITextToSpeechService>(provider => provider.GetRequiredService<WindowsTextToSpeechService>());
        services.AddSingleton<ISpeechPreparationService>(provider => provider.GetRequiredService<WindowsTextToSpeechService>());
        services.AddSingleton<Kora.Application.Voice.SpeechPreparationCoordinator>();
        services.AddSingleton<ISessionController, WindowsSessionController>();
        BundledRuntimeSetupComposition.Configure(services);
        services.AddSingleton<Kora.Core.Scripts.IScriptHost>(provider => new Kora.Windows.Scripts.WindowsScriptHost(
            provider.GetRequiredService<WindowsPowerShellSetupService>(), provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<Kora.Windows.Scripts.WindowsScriptHost>>()));
        services.AddSingleton<Kora.Core.Skills.IFixedSessionEffect, Kora.Windows.Skills.WindowsFixedSessionEffect>();
        services.AddSingleton<Kora.Tools.SessionControl.FixedSessionActionBroker>();
        services.AddSingleton<IApplicationProcessController, DesktopApplicationProcessController>();
        services.AddSingleton<ICurrentUserNameProvider, WindowsCurrentUserNameProvider>();
        services.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
        services.AddSingleton<Func<Window, IWindowsPresenceWindowInput>>(MainWindow.CreatePresenceInput);
        services.AddSingleton<Func<IMotionPreferenceSource>>(static () => new WindowsMotionPreferenceSource());
        services.AddSingleton<Func<nint, AvaloniaPresencePresenter.IBitmapTarget>>(AvaloniaPresencePresenter.CreateNativeTarget);
        services.AddSingleton<IApplicationInfo, AssemblyApplicationInfo>();
        services.AddSingleton<Kora.Core.Context.IPlainTextClipboardReader, Kora.Windows.Context.WindowsPlainTextClipboardReader>();
        services.AddSingleton<Kora.Tools.Clipboard.ClipboardSnapshotBroker>();
        services.AddSingleton<Kora.Tools.Clipboard.ClipboardRead>();
        services.AddSingleton<Kora.Core.Context.IClipboardReadWorkflow, Kora.Application.Context.ClipboardReadWorkflow>();
        services.AddSingleton<Kora.Tools.Clipboard.ClipboardReuse>();
        services.AddSingleton<Kora.Tools.Clipboard.ClipboardRevoke>();
        services.AddSingleton<Kora.Application.Context.ClipboardExplanationAdmission>();
        services.AddSingleton<Kora.Application.Context.ClipboardExplanationWorkflow>();
        services.AddSingleton<Kora.Application.Context.ClipboardPermissionSourceUsePolicy>();
        services.AddSingleton<Kora.Core.Context.IClipboardSourceUsePolicy>(provider =>
            provider.GetRequiredService<Kora.Application.Context.ClipboardPermissionSourceUsePolicy>());
        services.AddSingleton<Kora.Core.Context.IClipboardExplanationWorkflow>(provider =>
            provider.GetRequiredService<Kora.Application.Context.ClipboardExplanationWorkflow>());
        services.AddSingleton<Kora.Tools.Clipboard.ClipboardExplain>();
        services.AddSingleton<Kora.Core.Screen.IScreenCaptureSource, Kora.Windows.Screen.WindowsScreenCaptureSource>();
        services.AddSingleton<Kora.Core.Screen.ISystemInventorySource, Kora.Windows.Screen.WindowsSystemInventorySource>();
        services.AddSingleton<Kora.Tools.Screen.ScreenCapture>();
        services.AddSingleton<Kora.Tools.Screen.ScreenListMonitors>();
        services.AddSingleton<Kora.Tools.SystemInventory.SystemListApplications>();
        services.AddSingleton<Kora.Tools.SystemInventory.SystemListProcesses>();
        services.AddSingleton<Kora.Tools.SystemInventory.SystemListServices>();
        services.AddSingleton<Kora.Application.Screen.ScreenToolPermissionPolicy>();
        services.AddSingleton<Kora.Application.Screen.ScreenToolWorkflow>();
        services.AddSingleton<Kora.Windows.Context.WindowsLocalFileInspector>();
        services.AddSingleton<Kora.Core.Context.ILocalFileInspector>(provider =>
            provider.GetRequiredService<Kora.Windows.Context.WindowsLocalFileInspector>());
        services.AddSingleton<Kora.Core.KnowledgeSources.IKnowledgeSourceInspector>(provider =>
            provider.GetRequiredService<Kora.Windows.Context.WindowsLocalFileInspector>());
        services.AddSingleton<Kora.Application.KnowledgeSources.KnowledgeSourceOperations>();
        services.AddSingleton<Kora.Core.KnowledgeSources.IKnowledgeSourceCaptureLimitsPreferences,
            Kora.Application.Configuration.LocalKnowledgeSourceCaptureLimitsPreferences>();
        services.AddSingleton<Kora.Windows.KnowledgeSources.WindowsKnowledgeSourceStore>();
        services.AddSingleton<Kora.Tools.Files.LocalFilePreview>();
        services.AddSingleton<Kora.Tools.Files.LocalSessionFileAttach>();
        services.AddSingleton<SessionFileAttachmentService>();
        services.AddSingleton<SessionAttachmentAnswerWorkflow>();
        services.AddSingleton<SessionAttachmentCatalogueService>();
        services.AddSingleton<Kora.Tools.Files.LocalFileSearch>();
        services.AddSingleton<Kora.Tools.Files.LocalFileAnswer>();
        services.AddSingleton<Kora.Tools.Files.FolderAnswers.LocalFolderAnswer>();
        services.AddSingleton<Kora.Core.Context.ILocalFileModelUsePolicy>(provider =>
            provider.GetRequiredService<Kora.Application.Context.LocalSourceUsePolicy>());
        services.AddSingleton<Kora.Tools.Files.LocalFileRefresh>();
        services.AddSingleton<Kora.Core.Context.ILocalFileRetrieval, Kora.Core.Context.LocalFileLexicalRetrieval>();
        services.AddSingleton(provider =>
        {
            // Presentation eligibility reuses one session-lock query per UI dispatcher turn; other consumers stay live.
            var session = DispatcherTurnSessionController.ForUiDispatcher(provider.GetRequiredService<ISessionController>());
            var main = ActivatorUtilities.CreateInstance<MainViewModel>(provider, session);
            main.BindSessionPermissionDefaults(provider.GetRequiredService<SessionPermissionDefaultPreferences>());
            main.BindCallVoiceActivationVoiceEnablementPreferences(
                provider.GetRequiredService<LocalCallVoiceActivationVoiceEnablementPreferences>());
            main.BindModelReplySizes(provider.GetRequiredService<LocalModelReplySizePreferences>());
            main.BindBundledPromptSources(Kora.Definitions.Prompts.EmbeddedPromptCatalogue.Load());
            return main;
        });
    }
}