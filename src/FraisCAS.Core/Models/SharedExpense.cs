namespace FraisCAS.Core.Models;

/// <summary>
/// An expense shared among some members of the course, outside the tour rules (a meal paid by one person for others,
/// the café bill…). Unlike <see cref="Expense"/>, any member can add one, not only the CdC. It is settled with the
/// course costs but never counts in the course total, the cost per participant or the claim to the section.
/// </summary>
public sealed class SharedExpense
{
    /// <summary>Gets or sets the unique identifier of the expense.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Gets or sets the number of the expense on the server (unique within the course only), or null while it was
    /// never sent. Unlike people and expenses of the course, the server assigns it, since members add these at the
    /// same time.
    /// </summary>
    public int? ShareId { get; set; }

    /// <summary>Gets or sets what the expense was for (e.g. "Repas à la cabane").</summary>
    public string Label { get; set; } = "";

    /// <summary>Gets or sets the amount paid, in CHF.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the person who paid and must be reimbursed.</summary>
    public Guid? PayerId { get; set; }

    /// <summary>Gets or sets the people the expense was for, who share it in equal parts (the payer included if listed).</summary>
    public List<Guid> ForIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the person who added the expense, who may change or delete it; null when a CdC added it on this
    /// phone, or the owner of the course online. Set by the server from the access token, never trusted from a phone.
    /// </summary>
    public Guid? AuthorId { get; set; }

    /// <summary>Gets or sets the day of the expense, or null when it was not given.</summary>
    public DateTime? Date { get; set; }
}
