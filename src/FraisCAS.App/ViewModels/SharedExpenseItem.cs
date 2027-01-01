using FraisCAS.Core.Models;

namespace FraisCAS.ViewModels;

/// <summary>A shared expense in the list of the course page, ready for display.</summary>
/// <param name="Expense">The shared expense.</param>
/// <param name="Title">The label.</param>
/// <param name="AmountText">The formatted amount.</param>
/// <param name="Detail">Who paid, for whom, and who added it when it was someone else.</param>
/// <param name="CanChange">Whether this phone may change or delete it.</param>
/// <param name="HasWarning">Whether the payer is no longer in the course, or nobody is left to share it.</param>
public sealed record SharedExpenseItem(SharedExpense Expense, string Title, string AmountText, string Detail, bool CanChange, bool HasWarning);
