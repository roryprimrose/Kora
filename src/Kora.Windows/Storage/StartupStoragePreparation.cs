using System.Runtime.CompilerServices;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

/// <summary>
/// Performs one-time, data-free storage code preparation concurrently with instance verification.
/// It opens no database and reads no stored record; store admission keeps every check on its own path.
/// </summary>
public static class StartupStoragePreparation
{
    public static Task Start() => Task.Run(static () =>
    {
        // SQLite's static initialization loads the native engine. A failed type stays failed, so the store's own
        // initialization reports the same exception through its normal startup diagnostics.
        try { RuntimeHelpers.RunClassConstructor(typeof(SqliteConnection).TypeHandle); }
        catch (TypeInitializationException) { return; }
        WindowsSqliteHostInteractionStore.PrepareStartupSerialization();
    });
}
