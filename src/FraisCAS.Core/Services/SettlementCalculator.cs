using FraisCAS.Core.Models;

namespace FraisCAS.Core.Services;

public sealed record SettlementLine(
    Expense Expense,
    decimal Amount,
    SplitGroup Group,
    int GroupSize,
    Person? Payer);

/// <summary>Paid = argent avancé ; Share = part due ; Net &gt; 0 : reçoit, Net &lt; 0 : doit payer.</summary>
public sealed record PersonBalance(Person Person, decimal Paid, decimal Share)
{
    public decimal Net => Paid - Share;
}

public sealed record Transfer(Person From, Person To, decimal Amount);

public enum SettlementWarning
{
    NoPeople,
    ExpenseWithoutPayer,
    NoParticipantsOnlyLeaders,
}

public sealed class Settlement
{
    public required IReadOnlyList<SettlementLine> Lines { get; init; }
    public required IReadOnlyList<PersonBalance> Balances { get; init; }
    public required IReadOnlyList<Transfer> Transfers { get; init; }
    public required IReadOnlyList<SettlementWarning> Warnings { get; init; }

    public decimal Total => Lines.Sum(l => l.Amount);
    public int ParticipantCount { get; init; }
    public int LeaderCount { get; init; }
}

/// <summary>
/// Répartit les frais d'une course selon le règlement (art. 8) :
/// chaque frais est payé par une personne (PayerId), puis réparti à parts égales entre les
/// participants (ou entre tous, selon le type et les paramètres de la section).
/// Les virements à effectuer minimisent le nombre de transactions et sont arrondis au pas de la section.
/// </summary>
public static class SettlementCalculator
{
    public static Settlement Compute(Course course)
    {
        var p = course.Parameters;
        var people = course.People;
        var participants = people.Where(x => !x.IsLeader).ToList();
        var warnings = new List<SettlementWarning>();

        if (people.Count == 0) warnings.Add(SettlementWarning.NoPeople);
        else if (participants.Count == 0) warnings.Add(SettlementWarning.NoParticipantsOnlyLeaders);

        var paid = people.ToDictionary(x => x.Id, _ => 0m);
        var share = people.ToDictionary(x => x.Id, _ => 0m);
        var lines = new List<SettlementLine>();

        foreach (var expense in course.Expenses)
        {
            var amount = Math.Round(expense.ComputeAmount(p), 2, MidpointRounding.AwayFromZero);
            if (amount <= 0) continue;

            var group = expense.GetSplitGroup(p);
            // Sans participant (que des chefs), on répartit entre tous plutôt que de perdre le frais.
            var members = group == SplitGroup.Participants && participants.Count > 0 ? participants : people;
            var payer = people.FirstOrDefault(x => x.Id == expense.PayerId);

            lines.Add(new SettlementLine(expense, amount, members == people ? SplitGroup.Everyone : SplitGroup.Participants,
                members.Count, payer));

            if (payer is null)
            {
                if (!warnings.Contains(SettlementWarning.ExpenseWithoutPayer))
                    warnings.Add(SettlementWarning.ExpenseWithoutPayer);
                continue; // personne à rembourser : n'entre pas dans les soldes
            }
            if (members.Count == 0) continue;

            paid[payer.Id] += amount;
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
        };
    }

    /// <summary>Algorithme glouton : le plus gros débiteur paie le plus gros créancier, etc. (≤ n-1 virements).</summary>
    public static IReadOnlyList<Transfer> ComputeTransfers(IEnumerable<PersonBalance> balances, decimal roundingStep)
    {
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
