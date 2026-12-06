namespace Kora.Controls;

/// <summary>A number field that can replace an unfinished invalid entry with its current value.</summary>
internal interface IDiscardableNumberEntry
{
    void DiscardInvalidEntry();
}
