namespace FraisCAS.Core.Models;

public sealed class Person
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string? Phone { get; set; }
    public string? Email { get; set; }

    /// <summary>Chef de course / de cours : ne paie pas sa part des frais répartis entre participants.</summary>
    public bool IsLeader { get; set; }
}
