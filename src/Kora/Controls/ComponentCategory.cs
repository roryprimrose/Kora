namespace Kora.Controls;

/// <summary>Where a component comes from, in the order every component list shows them.</summary>
internal enum ComponentCategory
{
    /// <summary>Compiled into the Kora binaries.</summary>
    BuiltIn,

    /// <summary>Stored under Kora's app data folders, including items Kora creates in conversations.</summary>
    Kora,

    /// <summary>Personal sources, including explicitly chosen locations outside the profile.</summary>
    User,
}
