namespace Kora;

internal enum StartupPhase
{
    ManagedEntryPreparation,
    InstanceVerification,
    OwnershipAdmission,
    OwnerPreparation,
    FileLoggerCreation,
    ServicePreferences,
    TaskStoreInitialization,
    InteractionStoreInitialization,
    ServiceRegistration,
    ServiceProviderConstruction,
    LoggerFactoryInitialization,
    AuditRetentionPreparation,
    DiagnosticRetentionPreparation,
    DurableHostRecovery,
    SessionRetentionPreparation,
    ArtifactCatalogueStart,
    AvaloniaPlatformSetup,
    ApplicationXamlLoad,
    AvaloniaFrameworkStartup,
    MainViewModelConstruction,
    DesktopFrameworkInitialization,
    StartupUiIdle,
}
