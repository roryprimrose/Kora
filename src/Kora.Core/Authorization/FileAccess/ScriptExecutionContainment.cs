namespace Kora.Core.Authorization.FileAccess;

/// <summary>
/// How a script run executes. Only a contained run can have file-access grants enforced by brokered handles;
/// an ambient run could open files directly, so it never receives a card.
/// </summary>
public enum ScriptExecutionContainment { Contained, Ambient }
