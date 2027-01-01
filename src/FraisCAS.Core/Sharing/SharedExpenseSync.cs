using System.Text.Json;
using FraisCAS.Core.Models;

namespace FraisCAS.Core.Sharing;

/// <summary>What to send to the server for one shared expense.</summary>
public enum SharedExpenseChangeKind
{
    /// <summary>A new shared expense, which the server has never seen (no number yet).</summary>
    Add,

    /// <summary>A shared expense changed since the last synchronisation.</summary>
    Update,

    /// <summary>A shared expense deleted since the last synchronisation.</summary>
    Delete,
}

/// <summary>One shared expense to send to the server.</summary>
/// <param name="Kind">What to send.</param>
/// <param name="Expense">The shared expense: the local version, or the last synchronised one for a deletion.</param>
public sealed record SharedExpenseChange(SharedExpenseChangeKind Kind, SharedExpense Expense);

/// <summary>
/// Rights on the shared expenses and the changes a phone must send. Any member of a course may add shared expenses; a
/// participant may change or delete only their own, a CdC all of them.
/// </summary>
public static class SharedExpenseSync
{
    /// <summary>Serializer options: the model's defaults.</summary>
    private static readonly JsonSerializerOptions Options = new();

    /// <summary>Gets the person of the course this phone's link belongs to.</summary>
    /// <param name="course">The course.</param>
    /// <returns>The person, or null for a course of this phone only, the owner's phone, or a person no longer in the course.</returns>
    public static Person? Me(Course course) =>
        course.Sharing?.PersonShareId is { } n ? course.People.FirstOrDefault(p => p.ShareId == n) : null;

    /// <summary>Gets whether this phone may add shared expenses to a course.</summary>
    /// <param name="course">The course.</param>
    /// <returns>true for a course of this phone only, and for a shared course still synchronised.</returns>
    public static bool CanAdd(Course course) => course.Sharing is not { } s || !s.Detached;

    /// <summary>Gets whether this phone may change or delete a shared expense.</summary>
    /// <param name="course">The course.</param>
    /// <param name="expense">The shared expense.</param>
    /// <returns>
    /// true for a course of this phone only, for a CdC of a shared course, and for the participant who added the
    /// expense (or an expense not sent yet, which can only come from this phone).
    /// </returns>
    public static bool CanChange(Course course, SharedExpense expense)
    {
        if (course.Sharing is not { } s) return true;
        if (s.Detached) return false;
        if (s.Role != ShareRole.Reader) return true;
        return expense.ShareId is null || (expense.AuthorId is { } author && author == Me(course)?.Id);
    }

    /// <summary>
    /// Finds the shared expenses this phone changed since the last synchronisation and may send. Changes this phone is
    /// not allowed to send are left out: the next merge brings the server version back.
    /// </summary>
    /// <param name="course">The course on this phone.</param>
    /// <param name="synced">The shared expenses as last synchronised.</param>
    /// <returns>The additions, then the updates, then the deletions, in the order of the course.</returns>
    public static List<SharedExpenseChange> Pending(Course course, IReadOnlyList<SharedExpense> synced)
    {
        var before = synced.ToDictionary(e => e.Id);
        var now = course.SharedExpenses.Select(e => e.Id).ToHashSet();
        var changes = new List<SharedExpenseChange>();
        foreach (var e in course.SharedExpenses)
        {
            if (!CanChange(course, e)) continue;
            if (e.ShareId is null) changes.Add(new(SharedExpenseChangeKind.Add, e));
            else if (!before.TryGetValue(e.Id, out var old) || !Same(old, e)) changes.Add(new(SharedExpenseChangeKind.Update, e));
        }
        foreach (var old in synced.Where(e => !now.Contains(e.Id) && e.ShareId is not null))
        {
            if (CanChange(course, old)) changes.Add(new(SharedExpenseChangeKind.Delete, old));
        }
        return changes.OrderBy(c => c.Kind).ToList();
    }

    /// <summary>Records in the synchronised copy a change the server accepted, so that it is not sent again.</summary>
    /// <param name="synced">The shared expenses as last synchronised; updated in place.</param>
    /// <param name="change">The change the server accepted (for an addition, the expense now has its number).</param>
    public static void Accept(List<SharedExpense> synced, SharedExpenseChange change)
    {
        var index = synced.FindIndex(e => e.Id == change.Expense.Id);
        if (change.Kind == SharedExpenseChangeKind.Delete)
        {
            if (index >= 0) synced.RemoveAt(index);
            return;
        }
        var copy = Clone(change.Expense);
        if (index >= 0) synced[index] = copy;
        else synced.Add(copy);
    }

    /// <summary>Copies a shared expense, so that later edits on the page do not change the synchronised copy.</summary>
    /// <param name="expense">The shared expense.</param>
    /// <returns>An independent copy.</returns>
    public static SharedExpense Clone(SharedExpense expense) =>
        JsonSerializer.Deserialize<SharedExpense>(JsonSerializer.Serialize(expense, Options), Options)!;

    /// <summary>Compares two versions of a shared expense.</summary>
    /// <param name="a">One version.</param>
    /// <param name="b">The other version.</param>
    /// <returns>true if both have the same content.</returns>
    private static bool Same(SharedExpense a, SharedExpense b) =>
        JsonSerializer.Serialize(a, Options) == JsonSerializer.Serialize(b, Options);
}
