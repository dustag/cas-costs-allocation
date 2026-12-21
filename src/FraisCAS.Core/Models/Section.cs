namespace FraisCAS.Core.Models;

/// <summary>SAC section the user belongs to, with its own parameters.</summary>
public sealed class Section
{
    /// <summary>Gets or sets the unique identifier of the section.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Gets or sets the section name (e.g. "Yverdon").</summary>
    public string Name { get; set; } = "";

    /// <summary>Gets or sets the expense parameters of the section.</summary>
    public CostParameters Parameters { get; set; } = new();

    /// <summary>Returns the text shown in drop-down lists.</summary>
    /// <returns>The section name.</returns>
    public override string ToString() => Name;
}
