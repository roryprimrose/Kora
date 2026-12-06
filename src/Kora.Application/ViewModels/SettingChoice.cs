namespace Kora.Application.ViewModels;

/// <summary>One option of a settings dropdown, shown by its plain-English label.</summary>
public sealed record SettingChoice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}