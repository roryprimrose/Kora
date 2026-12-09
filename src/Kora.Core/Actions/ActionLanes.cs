namespace Kora.Core.Actions;

[Flags]
public enum ActionLanes
{
    None = 0,
    UserClick = 1,
    UserVoice = 2,
    UserText = 4,
    Model = 8,
}
