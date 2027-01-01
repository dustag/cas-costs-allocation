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

/// <summary>One shared expense of a settlement (<see cref="Course.SharedExpenses"/>).</summary>
/// <param name="Expense">The shared expense.</param>
/// <param name="Amount">The amount in CHF, rounded to the centime.</param>
/// <param name="Payer">The person to reimburse, or null if the payer is not (or no longer) in the course.</param>
/// <param name="Members">The people of the course who share it, in the order of the course.</param>
public sealed record SharedSettlementLine(SharedExpense Expense, decimal Amount, Person? Payer, IReadOnlyList<Person> Members)
{
    /// <summary>Gets the part of each member, in CHF, unrounded; 0 without members.</summary>
    public decimal PerMember => Members.Count == 0 ? 0m : Amount / Members.Count;
}

/// <summary>
/// Balance of one person: Paid = money advanced; Share = part owed; Net &gt; 0: receives, Net &lt; 0: must pay.
/// The course costs and the shared expenses are kept apart, since only the former follow the tour rules.
/// </summary>
/// <param name="Person">The person.</param>
/// <param name="Paid">The course costs advanced by the person, in CHF.</param>
/// <param name="Share">The share of the course costs owed by the person, in CHF.</param>
/// <param name="SharedPaid">The shared expenses advanced by the person, in CHF.</param>
/// <param name="SharedShare">The share of the shared expenses owed by the person, in CHF.</param>
public sealed record PersonBalance(Person Person, decimal Paid, decimal Share, decimal SharedPaid = 0m, decimal SharedShare = 0m)
{
    /// <summary>Gets the net balance of the course costs alone (Paid − Share).</summary>
    public decimal CourseNet => Paid - Share;

    /// <summary>Gets the net balance of the shared expenses alone (SharedPaid − SharedShare).</summary>
    public decimal SharedNet => SharedPaid - SharedShare;

    /// <summary>Gets the overall net balance: positive if the person receives money, negative if they must pay.</summary>
    public decimal Net => CourseNet + SharedNet;
}

/// <summary>A money transfer to make between two people.</summary>
/// <param name="From">The person who pays.</param>
/// <param name="To">The person who receives.</param>
/// <param name="Amount">The amount in CHF, rounded to the section's step.</param>
public sealed record Transfer(Person From, Person To, decimal Amount);

/// <summary>
/// Costs of one leader reimbursed by the section (Neuchâtel art. 6), unrounded.
/// </summary>
/// <param name="Leader">The leader (main leader or deputy).</param>
/// <param name="Car">The leader's per-head share of the car costs, in CHF.</param>
/// <param name="PublicTransport">The leader's half-fare train and bus tickets, in CHF.</param>
/// <param name="Lifts">The leader's half-fare ski lift tickets, in CHF.</param>
/// <param name="Overnight">The leader's overnight flat rates, after the maximum per person, in CHF.</param>
/// <param name="OvernightCapped">Whether the maximum per person reduced the overnight amount.</param>
public sealed record LeaderClaim(Person Leader, decimal Car, decimal PublicTransport, decimal Lifts, decimal Overnight, bool OvernightCapped)
{
    /// <summary>Gets the total reimbursed to this leader, in CHF.</summary>
    public decimal Total => Car + PublicTransport + Lifts + Overnight;
}

/// <summary>
/// Claim of the main leader to the section, as entered in the DropTour course report (Neuchâtel art. 8):
/// the leaders' costs minus the contributions and the Casco the main leader collected.
/// </summary>
public sealed class SectionClaim
{
    /// <summary>Gets the main leader, who collects the contributions, files the claim and pays the deputies.</summary>
    public required Person MainLeader { get; init; }

    /// <summary>Gets the costs of every leader, main leader first.</summary>
    public required IReadOnlyList<LeaderClaim> Leaders { get; init; }

    /// <summary>Gets the participants' contributions collected by the main leader, in CHF.</summary>
    public decimal Contributions { get; init; }

    /// <summary>Gets the Casco collected by the main leader, in CHF.</summary>
    public decimal Casco { get; init; }

    /// <summary>Gets the total costs of all leaders, in CHF.</summary>
    public decimal LeadersCosts => Leaders.Sum(l => l.Total);

    /// <summary>
    /// Gets the balance of the claim, in CHF: positive, the section pays it to the main leader; negative, the
    /// main leader pays it to the section (art. 8e).
    /// </summary>
    public decimal Balance => LeadersCosts - Contributions - Casco;
}

/// <summary>Issues detected while computing a settlement.</summary>
public enum SettlementWarning
{
    /// <summary>The course has no people.</summary>
    NoPeople,
    /// <summary>At least one expense has no payer and is therefore left out of the balances.</summary>
    ExpenseWithoutPayer,
    /// <summary>The course only has leaders, so costs are split among everyone.</summary>
    NoParticipantsOnlyLeaders,
    /// <summary>A shared expense has no payer in the course, or nobody to share it, and is left out of the balances.</summary>
    SharedExpenseIncomplete,
}

/// <summary>Result of <see cref="SettlementCalculator.Compute(Course)"/>.</summary>
public sealed class Settlement
{
    /// <summary>Gets the expense lines with a positive amount.</summary>
    public required IReadOnlyList<SettlementLine> Lines { get; init; }

    /// <summary>Gets the balance of every person of the course.</summary>
    public required IReadOnlyList<PersonBalance> Balances { get; init; }

    /// <summary>
    /// Gets the transfers that settle all balances; only the course costs when <see cref="PaymentsThroughLeader"/>
    /// (the shared expenses are then in <see cref="SharedTransfers"/>).
    /// </summary>
    public required IReadOnlyList<Transfer> Transfers { get; init; }

    /// <summary>Gets the shared expenses with a positive amount, in the order of the course.</summary>
    public IReadOnlyList<SharedSettlementLine> SharedLines { get; init; } = [];

    /// <summary>
    /// Gets the transfers that settle the shared expenses directly between people, when the course costs go through
    /// the main leader (<see cref="PaymentsThroughLeader"/>); empty otherwise, since they are then in
    /// <see cref="Transfers"/>.
    /// </summary>
    public IReadOnlyList<Transfer> SharedTransfers { get; init; } = [];

    /// <summary>Gets the warnings to show to the user.</summary>
    public required IReadOnlyList<SettlementWarning> Warnings { get; init; }

    /// <summary>Gets the total of all expense lines of the course, in CHF, without the shared expenses.</summary>
    public decimal Total => Lines.Sum(l => l.Amount);

    /// <summary>Gets the total of the shared expenses, in CHF.</summary>
    public decimal SharedTotal => SharedLines.Sum(l => l.Amount);

    /// <summary>Gets the number of participants (non-leaders).</summary>
    public int ParticipantCount { get; init; }

    /// <summary>Gets the number of leaders.</summary>
    public int LeaderCount { get; init; }

    /// <summary>Gets the number of participants who travel by their own means.</summary>
    public int IndependentCount { get; init; }

    /// <summary>Gets the Casco collected by the main leader for the section, in CHF (0 when none).</summary>
    public decimal Casco { get; init; }

    /// <summary>Gets whether every transfer goes through <see cref="MainLeader"/> (<see cref="Course.PaymentsThroughLeader"/>).</summary>
    public bool PaymentsThroughLeader { get; init; }

    /// <summary>Gets the main leader (first leader of the course), who collects the Casco and contributions; null without leader.</summary>
    public Person? MainLeader { get; init; }

    /// <summary>
    /// Gets the claim to the section when it reimburses the leaders (<see cref="CostParameters.SectionReimbursesLeaders"/>),
    /// or null otherwise or when the course has no leader.
    /// </summary>
    public SectionClaim? Claim { get; init; }
}

/// <summary>
/// Splits the expenses of a course according to the section's rules (e.g. Yverdon tour rules art. 8):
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

        // Section reimbursement mode (e.g. Neuchâtel): the first leader is the main leader, who collects the
        // contributions and files the claim; leaders' own costs are accumulated per leader instead of being shared.
        var sectionMode = p.SectionReimbursesLeaders;
        var mainLeader = people.FirstOrDefault(x => x.IsLeader);
        var leaderCosts = new Dictionary<Guid, (decimal Car, decimal Transport, decimal Lifts, decimal Overnight)>();
        // Updates the accumulated costs of one leader (local functions cannot carry XML documentation).
        void AddLeaderCost(Person leader, Func<(decimal Car, decimal Transport, decimal Lifts, decimal Overnight),
            (decimal, decimal, decimal, decimal)> update) =>
            leaderCosts[leader.Id] = update(leaderCosts.GetValueOrDefault(leader.Id));

        foreach (var expense in course.Expenses)
        {
            // Amounts are rounded to the centime here; rounding to the section step only applies to transfers.
            var amount = Math.Round(expense.ComputeAmount(p), 2, MidpointRounding.AwayFromZero);
            if (amount <= 0) continue;

            if (sectionMode && expense is LeaderOvernightExpense or LeaderPublicTransportExpense or LeaderLiftExpense)
            {
                // Reimbursed by the section to the leader concerned (Neuchâtel art. 6): not shared by the group.
                var leader = people.FirstOrDefault(x => x.Id == expense.PayerId);
                if (leader is null)
                {
                    if (!warnings.Contains(SettlementWarning.ExpenseWithoutPayer))
                        warnings.Add(SettlementWarning.ExpenseWithoutPayer);
                    continue;
                }
                AddLeaderCost(leader, c => expense switch
                {
                    LeaderOvernightExpense => (c.Car, c.Transport, c.Lifts, c.Overnight + amount),
                    LeaderPublicTransportExpense => (c.Car, c.Transport + amount, c.Lifts, c.Overnight),
                    _ => (c.Car, c.Transport, c.Lifts + amount, c.Overnight),
                });
                continue;
            }

            if (sectionMode && expense is CarExpense)
            {
                // Neuchâtel aide-mémoire § 2.3 and webinar examples: the car costs are split per head among everyone
                // who travelled, leaders included; the leaders then claim their share from the section.
                // Participants who came by their own means did not ride in the cars and pay nothing for them.
                var riders = people.Where(x => !x.IsIndependentParticipant).ToList();
                var driver = people.FirstOrDefault(x => x.Id == expense.PayerId);
                lines.Add(new SettlementLine(expense, amount, SplitGroup.Everyone, riders.Count, driver, independents.Count));
                if (driver is null || riders.Count == 0) continue; // a car always has its driver as payer
                paid[driver.Id] += amount;
                var perHead = amount / riders.Count; // unrounded so that balances sum exactly to zero
                foreach (var r in riders)
                {
                    share[r.Id] += perHead;
                    if (r.IsLeader) AddLeaderCost(r, c => (c.Car + perHead, c.Transport, c.Lifts, c.Overnight));
                }
                continue;
            }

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

        SectionClaim? claim = null;
        if (sectionMode && mainLeader is not null)
            claim = BuildSectionClaim(course, mainLeader, participants, leaderCosts, lines, paid, share);
        var casco = mainLeader is null ? 0m : AddCasco(course, mainLeader, lines, paid, share);
        if (claim is not null) claim = new SectionClaim
        {
            MainLeader = claim.MainLeader, Leaders = claim.Leaders, Contributions = claim.Contributions, Casco = casco,
        };

        var sharedPaid = people.ToDictionary(x => x.Id, _ => 0m);
        var sharedShare = people.ToDictionary(x => x.Id, _ => 0m);
        var sharedLines = AddSharedExpenses(course, sharedPaid, sharedShare, warnings);

        var balances = people.Select(x => new PersonBalance(x, paid[x.Id], share[x.Id], sharedPaid[x.Id], sharedShare[x.Id])).ToList();

        // The shared expenses are settled with the course costs, in one list of transfers (fewer transfers). When the
        // course costs go through the main leader, they are settled directly between people instead: the leader has
        // no reason to collect the café bill of the others.
        var through = course.PaymentsThroughLeader && mainLeader is not null;
        var transfers = through
            ? ComputeTransfersThrough(balances.Select(b => b with { SharedPaid = 0m, SharedShare = 0m }), mainLeader!, p.RoundingStep)
            : ComputeTransfers(balances, p.RoundingStep);
        var sharedTransfers = through
            ? ComputeTransfers(balances.Select(b => b with { Paid = 0m, Share = 0m }), p.RoundingStep)
            : [];

        return new Settlement
        {
            Lines = lines,
            Balances = balances,
            Transfers = transfers,
            SharedLines = sharedLines,
            SharedTransfers = sharedTransfers,
            Warnings = warnings,
            ParticipantCount = participants.Count,
            LeaderCount = people.Count - participants.Count,
            IndependentCount = independents.Count,
            Claim = claim,
            Casco = casco,
            MainLeader = mainLeader,
            PaymentsThroughLeader = course.PaymentsThroughLeader && mainLeader is not null,
        };
    }

    /// <summary>
    /// Splits the shared expenses of the course in equal parts among the people each one was for. They follow no tour
    /// rule: leaders pay their part like anyone else, and nothing reaches the course lines or the claim to the section.
    /// </summary>
    /// <param name="course">The course.</param>
    /// <param name="paid">The shared expenses advanced, by person id; updated in place.</param>
    /// <param name="share">The shares of the shared expenses owed, by person id; updated in place.</param>
    /// <param name="warnings">The warnings; <see cref="SettlementWarning.SharedExpenseIncomplete"/> is added when needed.</param>
    /// <returns>The shared expenses with a positive amount.</returns>
    private static List<SharedSettlementLine> AddSharedExpenses(Course course, Dictionary<Guid, decimal> paid,
        Dictionary<Guid, decimal> share, List<SettlementWarning> warnings)
    {
        var lines = new List<SharedSettlementLine>();
        foreach (var expense in course.SharedExpenses)
        {
            var amount = Math.Round(expense.Amount, 2, MidpointRounding.AwayFromZero);
            if (amount <= 0) continue;
            // People removed from the course since simply drop out of the expense.
            var members = course.People.Where(x => expense.ForIds.Contains(x.Id)).ToList();
            var payer = course.People.FirstOrDefault(x => x.Id == expense.PayerId);
            lines.Add(new SharedSettlementLine(expense, amount, payer, members));
            if (payer is null || members.Count == 0)
            {
                if (!warnings.Contains(SettlementWarning.SharedExpenseIncomplete))
                    warnings.Add(SettlementWarning.SharedExpenseIncomplete);
                continue; // nobody to reimburse or nobody to pay: left out of the balances
            }
            paid[payer.Id] += amount;
            // Shares are kept unrounded so that balances sum exactly to zero; only transfers are rounded.
            foreach (var m in members) share[m.Id] += amount / members.Count;
        }
        return lines;
    }

    /// <summary>
    /// Adds the Casco line (vehicle damage fund) owed to the main leader, who collects it for the section
    /// (Neuchâtel aide-mémoire § 2.3, car travel): everyone who rode in the cars pays it, leaders included; the
    /// public transport example of the Neuchâtel webinar has none, and autonomous participants did not ride.
    /// </summary>
    /// <param name="course">The course.</param>
    /// <param name="mainLeader">The main leader (first leader of the course).</param>
    /// <param name="lines">The settlement lines; the Casco line is appended.</param>
    /// <param name="paid">The amounts advanced, by person id; updated in place.</param>
    /// <param name="share">The shares owed, by person id; updated in place.</param>
    /// <returns>The Casco collected, in CHF (0 when the section has none or the course has no car).</returns>
    private static decimal AddCasco(Course course, Person mainLeader, List<SettlementLine> lines,
        Dictionary<Guid, decimal> paid, Dictionary<Guid, decimal> share)
    {
        var p = course.Parameters;
        var riders = course.People.Where(x => !x.IsIndependentParticipant).ToList();
        if (p.CascoPerPerson <= 0 || riders.Count == 0 || !course.Expenses.OfType<CarExpense>().Any(c => c.ComputeAmount(p) > 0))
            return 0m;
        var cascoExpense = new CascoExpense(p.CascoPerPerson, riders.Count) { PayerId = mainLeader.Id };
        var casco = cascoExpense.ComputeAmount(p);
        lines.Add(new SettlementLine(cascoExpense, casco, SplitGroup.Everyone, riders.Count, mainLeader));
        paid[mainLeader.Id] += casco;
        foreach (var x in riders) share[x.Id] += casco / riders.Count;
        return casco;
    }

    /// <summary>
    /// Adds the contribution line owed to the main leader, and builds the claim to the section, without the Casco
    /// (Neuchâtel "Règlement sur le défraiement des CdC" art. 6, 8 and 9).
    /// </summary>
    /// <param name="course">The course.</param>
    /// <param name="mainLeader">The main leader (first leader of the course).</param>
    /// <param name="participants">The participants (non-leaders).</param>
    /// <param name="leaderCosts">The leaders' own costs accumulated so far, by person id.</param>
    /// <param name="lines">The settlement lines; the contribution line is appended.</param>
    /// <param name="paid">The amounts advanced, by person id; updated in place.</param>
    /// <param name="share">The shares owed, by person id; updated in place.</param>
    /// <returns>The claim of the main leader to the section.</returns>
    private static SectionClaim BuildSectionClaim(Course course, Person mainLeader, List<Person> participants,
        Dictionary<Guid, (decimal Car, decimal Transport, decimal Lifts, decimal Overnight)> leaderCosts,
        List<SettlementLine> lines, Dictionary<Guid, decimal> paid, Dictionary<Guid, decimal> share)
    {
        var p = course.Parameters;
        var people = course.People;

        // Art. 9: each participant pays a fixed amount per day of a technical course to the main leader.
        // Recorded as advanced by the main leader, so that every participant owes it to them.
        var contributions = 0m;
        if (course.ParticipantContribution && p.ContributionPerDay > 0 && participants.Count > 0)
        {
            var contribution = new ContributionExpense(p.ContributionPerDay, Math.Max(1, course.Days), participants.Count)
                { PayerId = mainLeader.Id };
            contributions = contribution.ComputeAmount(p);
            lines.Add(new SettlementLine(contribution, contributions, SplitGroup.Participants, participants.Count, mainLeader));
            paid[mainLeader.Id] += contributions;
            foreach (var x in participants) share[x.Id] += contributions / participants.Count;
        }

        // Art. 6: same reimbursement for the main leader and the deputies; overnight stays are limited per person (6.2c).
        var claims = people.Where(x => x.IsLeader || leaderCosts.ContainsKey(x.Id))
            .OrderByDescending(x => x == mainLeader)
            .Select(x =>
            {
                var c = leaderCosts.GetValueOrDefault(x.Id);
                var capped = p.MaxOvernightPerPerson > 0 && c.Overnight > p.MaxOvernightPerPerson;
                return new LeaderClaim(x, c.Car, c.Transport, c.Lifts, capped ? p.MaxOvernightPerPerson : c.Overnight, capped);
            })
            .ToList();

        // The Casco is added afterwards (AddCasco), since it also applies when the section does not reimburse the leaders.
        return new SectionClaim { MainLeader = mainLeader, Leaders = claims, Contributions = contributions };
    }

    /// <summary>
    /// Splits a car expense when some participants come by their own means (usage of many sections, Yverdon art. 8.3):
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

    /// <summary>
    /// Transfers when every payment goes through one person (the main leader): each debtor pays the hub their whole
    /// debt, then the hub pays each creditor their whole credit. Debts are listed first, since the hub pays back with
    /// the money collected.
    /// </summary>
    /// <param name="balances">The balances of every person.</param>
    /// <param name="hub">The person who collects and pays back; their own balance is settled by the difference.</param>
    /// <param name="roundingStep">The rounding step applied to each transfer, in CHF (0 = round to the centime).</param>
    /// <returns>The list of transfers, each with a positive rounded amount, largest first then by name within each direction.</returns>
    public static IReadOnlyList<Transfer> ComputeTransfersThrough(IEnumerable<PersonBalance> balances, Person hub, decimal roundingStep)
    {
        // Each transfer is rounded on its own: the hub absorbs the rounding residue (a few centimes at most).
        var others = balances.Where(b => b.Person != hub)
            .Select(b => (b.Person, Amount: Money.Round(Math.Abs(b.Net), roundingStep), Pays: b.Net < 0))
            .Where(x => x.Amount > 0)
            .ToList();
        return others.Where(x => x.Pays).OrderByDescending(x => x.Amount).ThenBy(x => x.Person.Name).Select(x => new Transfer(x.Person, hub, x.Amount))
            .Concat(others.Where(x => !x.Pays).OrderByDescending(x => x.Amount).ThenBy(x => x.Person.Name).Select(x => new Transfer(hub, x.Person, x.Amount)))
            .ToList();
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
