namespace Kora.Controls;

/// <summary>An add action offered from a component category's context menu.</summary>
internal sealed record ComponentCategoryAction(string Caption, Action Run);
