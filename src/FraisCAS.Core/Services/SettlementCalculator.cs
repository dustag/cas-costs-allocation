using FraisCAS.Core.Models;

namespace FraisCAS.Core.Services;

/// <summary>One expense line of a settlement.</summary>
/// <param name="Expense">The expense.</param>
/// <param name="Amount">The computed amount in CHF, rounded to the centime.</param>
/// <param name="Group">The group the expense was actually split among.</param>
/// <param name="GroupSize">The number of people sharing the expense.</param>
/// <param name="Payer">The person to reimburse, or null if none was selected.</param>
/// <param name="IndependentCount">
/// For a car split with participants travelling by their own means: how many of them only pay their part of
/// the leaders' share. <see cref="GroupSize"/> is then the number of people travelling together. 0 otherwise.
/// </param>
public sealed record SettlementLine(
    Expense Expense,
    decimal Amount,
    SplitGroup Group,
    int GroupSize,
    Person? Payer,
    int IndependentCount = 0);

/// <summary>Balance of one person: Paid = money advanced; Share = part owed; Net &gt; 0: receives, Net &lt; 0: must pay.</summary>
/// <param name="Person">The person.</param>
/// <param name="Paid">The total amount advanced by the person, in CHF.</param>
/// <param name="Share">The total share owed by the person, in CHF.</param>
public sealed record PersonBalance(Person Person, decimal Paid, decimal Share)
{
    /// <summary>Gets the net balance (Paid − Share): positive if the person receives money, negative if they must pay.</summary>
    public decimal Net => Paid - Share;
}

/// <summary>A money transfer to make between two people.</summary>
/// <param name="From">The person who pays.</param>
/// <param name="To">The person who receives.</param>
/// <param name="Amount">The amount in CHF, rounded to the section's step.</param>
public sealed record Transfer(Person From, Person To, decimal Amount);

/// <summary>Issues detected while computing a settlement.</summary>
public enum SettlementWarning
{
    /// <summary>The course has no people.</summary>
    NoPeople,
    /// <summary>At least one expense has no payer and is therefore left out of the balances.</summary>
    ExpenseWithoutPayer,
    /// <summary>The course only has leaders, so costs are split among everyone.</summary>
    NoParticipantsOnlyLeaders,
}

/// <summary>Result of <see cref="SettlementCalculator.Compute(Course)"/>.</summary>
public sealed class Settlement
{
    /// <summary>Gets the expense lines with a positive amount.</summary>
    public required IReadOnlyList<SettlementLine> Lines { get; init; }

    /// <summary>Gets the balance of every person of the course.</summary>
    public required IReadOnlyList<PersonBalance> Balances { get; init; }

    /// <summary>Gets the transfers that settle all balances.</summary>
    public required IReadOnlyList<Transfer> Transfers { get; init; }

    /// <summary>Gets the warnings to show to the user.</summary>
    public required IReadOnlyList<SettlementWarning> Warnings { get; init; }

    /// <summary>Gets the total of all expense lines, in CHF.</summary>
    public decimal Total => Lines.Sum(l => l.Amount);

    /// <summary>Gets the number of participants (non-leaders).</summary>
    public int ParticipantCount { get; init; }

    /// <summary>Gets the number of leaders.</summary>
    public int LeaderCount { get; init; }

    /// <summary>Gets the number of participants who travel by their own means.</summary>
    public int IndependentCount { get; init; }
}

/// <summary>
/// Splits the expenses of a course according to the tour rules (art. 8):
/// each expense is paid by one person (PayerId), then split equally among the
/// participants (or among everyone, depending on the kind and the section parameters).
/// The resulting transfers minimise the number of transactions and are rounded to the section's step.
/// </summary>
public static class SettlementCalculator
{
    /// <summary>Computes the settlement of a course.</summary>
    /// <param name="course">The course with its people, expenses and parameters.</param>
    /// <returns>The expense lines, balances, transfers and warnings.</returns>
    public static Settlement Compute(Course course)
    {
        var p = course.Parameters;
        var people = course.People;
        var participants = people.Where(x => !x.IsLeader).ToList();
        var independents = participants.Where(x => x.TravelsIndependently).ToList();
        var warnings = new List<SettlementWarning>();

        if (people.Count == 0) warnings.Add(SettlementWarning.NoPeople);
        else if (participants.Count == 0) warnings.Add(SettlementWarning.NoParticipantsOnlyLeaders);

        var paid = people.ToDictionary(x => x.Id, _ => 0m);
        var share = people.ToDictionary(x => x.Id, _ => 0m);
        var lines = new List<SettlementLine>();

        foreach (var expense in course.Expenses)
        {
            // Amounts are rounded to the centime here; rounding to the section step only applies to transfers.
            var amount = Math.Round(expense.ComputeAmount(p), 2, MidpointRounding.AwayFromZero);
            if (amount <= 0) continue;

            var group = expense.GetSplitGroup(p);
            // With no participant (leaders only), split among everyone rather than losing the expense.
            var members = group == SplitGroup.Participants && participants.Count > 0 ? participants : people;
            var payer = people.FirstOrDefault(x => x.Id == expense.PayerId);
            var travellers = people.Where(x => !x.IsIndependentParticipant).ToList();
            // Participants coming by their own means did not ride in the cars: they only share the leaders' part,
            // or nothing depending on the section. If they pay nothing and no participant travelled, the normal
            // split applies so that the leaders' car costs are still paid by the participants.
            var splitByTravel = expense is CarExpense && independents.Count > 0 && participants.Count > 0 && travellers.Count > 0
                && (p.AutonomousShareLeadersCarCosts || travellers.Count(x => !x.IsLeader) > 0);

            lines.Add(splitByTravel
                ? new SettlementLine(expense, amount, group, travellers.Count, payer, independents.Count)
                : new SettlementLine(expense, amount, members == people ? SplitGroup.Everyone : SplitGroup.Participants,
                    members.Count, payer));

            if (payer is null)
            {
                if (!warnings.Contains(SettlementWarning.ExpenseWithoutPayer))
                    warnings.Add(SettlementWarning.ExpenseWithoutPayer);
                continue; // nobody to reimburse: not included in the balances
            }
            if (members.Count == 0) continue;

            paid[payer.Id] += amount;
            if (splitByTravel)
            {
                // The leaders' share goes to all participants, or only to the travelling ones (section parameter).
                var leaderShareMembers = p.AutonomousShareLeadersCarCosts ? participants : travellers.Where(x => !x.IsLeader).ToList();
                ShareCarByTravel(amount, group, travellers, leaderShareMembers, share);
                continue;
            }
            // Shares are kept unrounded so that balances sum exactly to zero.
            var part = amount / members.Count;
            foreach (var m in members) share[m.Id] += part;
        }

        var balances = people.Select(x => new PersonBalance(x, paid[x.Id], share[x.Id])).ToList();

        return new Settlement
        {
            Lines = lines,
            Balances = balances,
            Transfers = ComputeTransfers(balances, p.RoundingStep),
            Warnings = warnings,
            ParticipantCount = participants.Count,
            LeaderCount = people.Count - participants.Count,
            IndependentCount = independents.Count,
        };
    }

    /// <summary>
    /// Splits a car expense when some participants come by their own means (usage of many sections, art. 8.3):
    /// the cost is divided per head among the people travelling together (leaders included). Each travelling
    /// participant pays their head share; the leaders' head shares are split among <paramref name="leaderShareMembers"/>:
    /// all participants (autonomous ones then only pay that part) or only the travelling ones (they pay nothing).
    /// When leaders share car costs, everyone travelling pays their head share and independent participants pay nothing.
    /// </summary>
    /// <param name="amount">The amount of the car expense, in CHF.</param>
    /// <param name="group">The split group of car costs given by the section parameters.</param>
    /// <param name="travellers">The people who travelled together (leaders and non-independent participants).</param>
    /// <param name="leaderShareMembers">The participants who share the leaders' head shares; never empty.</param>
    /// <param name="share">The shares being accumulated, by person id; updated in place.</param>
    private static void ShareCarByTravel(decimal amount, SplitGroup group, List<Person> travellers,
        List<Person> leaderShareMembers, Dictionary<Guid, decimal> share)
    {
        // Shares are kept unrounded so that balances sum exactly to zero.
        var perHead = amount / travellers.Count;
        if (group == SplitGroup.Everyone)
        {
            foreach (var t in travellers) share[t.Id] += perHead;
            return;
        }
        foreach (var t in travellers.Where(x => !x.IsLeader)) share[t.Id] += perHead;
        var leadersPart = perHead * travellers.Count(x => x.IsLeader);
        if (leadersPart == 0) return;
        var partOfLeaders = leadersPart / leaderShareMembers.Count;
        foreach (var m in leaderShareMembers) share[m.Id] += partOfLeaders;
    }

    /// <summary>Greedy algorithm: the largest debtor pays the largest creditor, and so on (at most n-1 transfers).</summary>
    /// <param name="balances">The balances of every person.</param>
    /// <param name="roundingStep">The rounding step applied to each transfer, in CHF (0 = round to the centime).</param>
    /// <returns>The list of transfers, each with a positive rounded amount.</returns>
    public static IReadOnlyList<Transfer> ComputeTransfers(IEnumerable<PersonBalance> balances, decimal roundingStep)
    {
        // Half a centime: smaller residues come from dividing amounts and are ignored.
        const decimal epsilon = 0.005m;
        var debtors = balances.Where(b => b.Net < -epsilon)
            .Select(b => (b.Person, Amount: -b.Net)).OrderByDescending(x => x.Amount).ToList();
        var creditors = balances.Where(b => b.Net > epsilon)
            .Select(b => (b.Person, Amount: b.Net)).OrderByDescending(x => x.Amount).ToList();

        var transfers = new List<Transfer>();
        int i = 0, j = 0;
        while (i < debtors.Count && j < creditors.Count)
        {
            var amount = Math.Min(debtors[i].Amount, creditors[j].Amount);
            // Only the displayed transfer is rounded; the remaining balances use the exact amount
            // so that rounding errors do not accumulate from one transfer to the next.
            var rounded = Money.Round(amount, roundingStep);
            if (rounded > 0) transfers.Add(new Transfer(debtors[i].Person, creditors[j].Person, rounded));

            debtors[i] = (debtors[i].Person, debtors[i].Amount - amount);
            creditors[j] = (creditors[j].Person, creditors[j].Amount - amount);
            if (debtors[i].Amount <= epsilon) i++;
            if (creditors[j].Amount <= epsilon) j++;
        }
        return transfers;
    }
}
