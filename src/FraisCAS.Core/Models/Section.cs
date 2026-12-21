namespace FraisCAS.Core.Models;

/// <summary>Section du CAS à laquelle appartient l'utilisateur, avec ses propres paramètres.</summary>
public sealed class Section
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public CostParameters Parameters { get; set; } = new();

    /// <summary>Texte affiché dans les listes déroulantes.</summary>
    public override string ToString() => Name;
}
