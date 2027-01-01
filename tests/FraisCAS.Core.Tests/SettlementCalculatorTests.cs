using System.Text.Json;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;

namespace FraisCAS.Core.Tests;

/// <summary>Unit tests for <see cref="SettlementCalculator"/> and <see cref="Money"/>.</summary>
public class SettlementCalculatorTests
{
    /// <summary>Builds a sample course with one leader and three participants, without expenses.</summary>
    /// <returns>The course, its leader and the three participants A, B and C.</returns>
    private static (Course course, Person leader, Person a, Person b, Person c) Sample()
    {
        var leader = new Person { Name = "CdC", IsLeader = true };
        var a = new Person { Name = "A" };
        var b = new Person { Name = "B" };
        var c = new Person { Name = "C" };
        var course = new Course { People = [leader, a, b, c] };
        return (course, leader, a, b, c);
    }

    /// <summary>By default (Yverdon art. 8.3), car costs are split among participants only.</summary>
    [Fact]
    public void Car_costs_are_split_among_participants_only_by_default()
    {
        var (course, leader, a, b, c) = Sample();
        // Leader's car: 120 km × 0.50 = 60.–, split among 3 participants = 20.– each.
        course.Expenses.Add(new CarExpense { PayerId = leader.Id, Kilometers = 120 });

        var s = SettlementCalculator.Compute(course);

        Assert.Equal(60m, s.Total);
        Assert.Equal(0m, s.Balances.Single(x => x.Person == leader).Share);
        Assert.All(new[] { a, b, c }, p => Assert.Equal(20m, s.Balances.Single(x => x.Person == p).Share));
        Assert.Equal(3, s.Transfers.Count);
        Assert.All(s.Transfers, t => { Assert.Equal(leader, t.To); Assert.Equal(20m, t.Amount); });
    }

    /// <summary>Leaders pay their share of car costs when the section parameter says so.</summary>
    [Fact]
    public void Leaders_share_car_costs_when_section_says_so()
    {
        var (course, leader, a, _, _) = Sample();
        course.Parameters.LeadersShareCarCosts = true;
        course.Expenses.Add(new CarExpense { PayerId = a.Id, Kilometers = 100 }); // 50.–

        var s = SettlementCalculator.Compute(course);

        Assert.Equal(12.5m, s.Balances.Single(x => x.Person == leader).Share);
        Assert.Equal(37.5m, s.Balances.Single(x => x.Person == a).Net);
    }

    /// <summary>The overnight price is capped per night (Yverdon art. 8.4).</summary>
    [Fact]
    public void Overnight_is_capped_per_night()
    {
        var (course, leader, _, _, _) = Sample();
        course.Parameters.MaxOvernightPerNight = 40m;
        var e = new LeaderOvernightExpense { PayerId = leader.Id, Nights = 2, PricePerNight = 65m };
        course.Expenses.Add(e);

        Assert.True(e.IsCapped(course.Parameters));
        Assert.Equal(80m, SettlementCalculator.Compute(course).Total);
    }

    /// <summary>
    /// By default, transfers are rounded to the nearest franc, not truncated: 16.67 gives 17 (not 16) and 16.40 gives 16
    /// (not 17).
    /// </summary>
    /// <param name="amount">The leader's public transport ticket, shared by the three participants.</param>
    /// <param name="expected">The expected transfer of each participant.</param>
    [Theory]
    [InlineData(50, 17)]   // 16.666… each
    [InlineData(49.2, 16)] // 16.40 each
    public void Transfers_are_rounded_to_the_nearest_franc_by_default(decimal amount, decimal expected)
    {
        var (course, leader, _, _, _) = Sample();
        Assert.Equal(1m, new CostParameters().RoundingStep);
        course.Expenses.Add(new LeaderPublicTransportExpense { PayerId = leader.Id, Amount = amount });

        var s = SettlementCalculator.Compute(course);

        Assert.All(s.Transfers, t => Assert.Equal(expected, t.Amount));
    }

    /// <summary>Transfers are rounded to 5 centimes when the section uses that step.</summary>
    [Fact]
    public void Transfers_are_rounded_to_five_centimes()
    {
        var (course, leader, _, _, _) = Sample();
        course.Parameters.RoundingStep = 0.05m;
        course.Expenses.Add(new LeaderPublicTransportExpense { PayerId = leader.Id, Amount = 50m }); // 16.666… each

        var s = SettlementCalculator.Compute(course);

        Assert.All(s.Transfers, t => Assert.Equal(16.65m, t.Amount));
    }

    /// <summary>Several payers are netted out with at most n-1 transfers.</summary>
    [Fact]
    public void Several_payers_are_netted_with_minimal_transfers()
    {
        var (course, leader, a, b, c) = Sample();
        course.Expenses.Add(new CarExpense { PayerId = a.Id, Kilometers = 180 });      // 90.–
        course.Expenses.Add(new CarExpense { PayerId = leader.Id, Kilometers = 60 });  // 30.–
        course.Expenses.Add(new GuideExpense { PayerId = b.Id, Amount = 300m });        // 300.–
        // Total 420.– / 3 participants = 140.– each.

        var s = SettlementCalculator.Compute(course);

        Assert.Equal(420m, s.Total);
        Assert.Equal(-50m, s.Balances.Single(x => x.Person == a).Net);
        Assert.Equal(160m, s.Balances.Single(x => x.Person == b).Net);
        Assert.Equal(-140m, s.Balances.Single(x => x.Person == c).Net);
        Assert.Equal(30m, s.Balances.Single(x => x.Person == leader).Net);
        Assert.True(s.Transfers.Count <= 3);
        Assert.Equal(190m, s.Transfers.Sum(t => t.Amount));
    }

    /// <summary>An expense without payer raises a warning and produces no transfer.</summary>
    [Fact]
    public void Expense_without_payer_is_reported()
    {
        var (course, _, _, _, _) = Sample();
        course.Expenses.Add(new OtherExpense { Label = "Corde", Amount = 30m });

        var s = SettlementCalculator.Compute(course);

        Assert.Contains(SettlementWarning.ExpenseWithoutPayer, s.Warnings);
        Assert.Empty(s.Transfers);
    }

    /// <summary>A course survives a JSON round trip with its polymorphic expense types.</summary>
    [Fact]
    public void Course_roundtrips_through_json_with_expense_kinds()
    {
        var (course, leader, _, _, _) = Sample();
        course.Expenses.Add(new CarExpense { PayerId = leader.Id, Kilometers = 10, Extras = 5 });
        course.Expenses.Add(new OtherExpense { Label = "x", Amount = 1, Split = SplitGroup.Everyone });

        var json = JsonSerializer.Serialize(course);
        var back = JsonSerializer.Deserialize<Course>(json)!;

        Assert.IsType<CarExpense>(back.Expenses[0]);
        Assert.Equal(SplitGroup.Everyone, Assert.IsType<OtherExpense>(back.Expenses[1]).Split);
    }

    /// <summary><see cref="Money.TryParse"/> accepts Swiss-style inputs.</summary>
    /// <param name="text">The text entered by the user.</param>
    /// <param name="expected">The expected value, in invariant culture.</param>
    [Theory]
    [InlineData("12,50", "12.5")]
    [InlineData("1'234.05", "1234.05")]
    [InlineData("CHF 7", "7")]
    public void Money_parses_swiss_inputs(string text, string expected)
    {
        Assert.True(Money.TryParse(text, out var v));
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), v);
    }

    /// <summary>
    /// Builds the example of the rules for participants coming by their own means: one leader and five
    /// participants travel in two cars (60.– + 48.– = 108.–), a sixth participant comes by their own means.
    /// </summary>
    /// <returns>The course, its leader, the five travelling participants and the independent one.</returns>
    private static (Course course, Person leader, List<Person> travelling, Person independent) OwnMeansSample()
    {
        var leader = new Person { Name = "CdC", IsLeader = true };
        var travelling = Enumerable.Range(1, 5).Select(i => new Person { Name = "P" + i }).ToList();
        var independent = new Person { Name = "Own", TravelsIndependently = true };
        var course = new Course { People = [leader, .. travelling, independent] };
        course.Expenses.Add(new CarExpense { PayerId = leader.Id, Kilometers = 120 });        // 60.–
        course.Expenses.Add(new CarExpense { PayerId = travelling[0].Id, Kilometers = 96 }); // 48.–
        return (course, leader, travelling, independent);
    }

    /// <summary>
    /// A participant coming by their own means only pays their part of the leader's share of car costs:
    /// 108.– / 6 travellers = 18.– per head; the leader's 18.– are split among the 6 participants (3.– each).
    /// </summary>
    [Fact]
    public void Independent_participant_only_pays_part_of_leader_car_share()
    {
        var (course, leader, travelling, independent) = OwnMeansSample();

        var s = SettlementCalculator.Compute(course);

        Assert.Equal(108m, s.Total);
        Assert.Equal(0m, s.Balances.Single(x => x.Person == leader).Share);
        Assert.All(travelling, p => Assert.Equal(21m, s.Balances.Single(x => x.Person == p).Share));
        Assert.Equal(3m, s.Balances.Single(x => x.Person == independent).Share);
        Assert.Equal(0m, s.Balances.Sum(b => b.Net));
        Assert.Equal(1, s.IndependentCount);
        Assert.All(s.Lines, l => { Assert.Equal(6, l.GroupSize); Assert.Equal(1, l.IndependentCount); });
    }

    /// <summary>Non-car costs (here the leader's train ticket) are still split among all participants, independent ones included.</summary>
    [Fact]
    public void Independent_participant_pays_full_share_of_other_leader_costs()
    {
        var (course, leader, travelling, independent) = OwnMeansSample();
        course.Expenses.Clear();
        course.Expenses.Add(new LeaderPublicTransportExpense { PayerId = leader.Id, Amount = 30m });

        var s = SettlementCalculator.Compute(course);

        Assert.All(travelling.Append(independent), p => Assert.Equal(5m, s.Balances.Single(x => x.Person == p).Share));
    }

    /// <summary>When leaders pay their own share of car costs, a participant coming by their own means pays nothing for the cars.</summary>
    [Fact]
    public void Independent_participant_pays_no_car_costs_when_leaders_share_them()
    {
        var (course, leader, travelling, independent) = OwnMeansSample();
        course.Parameters.LeadersShareCarCosts = true;

        var s = SettlementCalculator.Compute(course);

        Assert.Equal(18m, s.Balances.Single(x => x.Person == leader).Share);
        Assert.All(travelling, p => Assert.Equal(18m, s.Balances.Single(x => x.Person == p).Share));
        Assert.Equal(0m, s.Balances.Single(x => x.Person == independent).Share);
    }

    /// <summary>The "own means" flag of a leader is ignored: leaders always count as travelling.</summary>
    [Fact]
    public void Own_means_flag_is_ignored_for_leaders()
    {
        var (course, leader, a, b, c) = Sample();
        leader.TravelsIndependently = true;
        course.Expenses.Add(new CarExpense { PayerId = leader.Id, Kilometers = 120 }); // 60.–

        var s = SettlementCalculator.Compute(course);

        Assert.All(new[] { a, b, c }, p => Assert.Equal(20m, s.Balances.Single(x => x.Person == p).Share));
        Assert.Equal(0, s.Lines.Single().IndependentCount);
    }

    /// <summary>
    /// When the section says autonomous participants pay no car costs, the leader's head share (18.–) is split
    /// among the 5 travelling participants only: 18.– + 3.60 each, nothing for the autonomous participant.
    /// </summary>
    [Fact]
    public void Autonomous_participant_pays_no_car_costs_when_section_says_so()
    {
        var (course, leader, travelling, independent) = OwnMeansSample();
        course.Parameters.AutonomousShareLeadersCarCosts = false;

        var s = SettlementCalculator.Compute(course);

        Assert.Equal(0m, s.Balances.Single(x => x.Person == leader).Share);
        Assert.All(travelling, p => Assert.Equal(21.6m, s.Balances.Single(x => x.Person == p).Share));
        Assert.Equal(0m, s.Balances.Single(x => x.Person == independent).Share);
        Assert.Equal(0m, s.Balances.Sum(b => b.Net));
    }

    /// <summary>If every participant is autonomous and they pay no car costs, the leader's car is still paid by the participants.</summary>
    [Fact]
    public void Leader_car_is_still_paid_when_all_participants_are_autonomous()
    {
        var (course, leader, a, b, c) = Sample();
        course.Parameters.AutonomousShareLeadersCarCosts = false;
        foreach (var x in new[] { a, b, c }) x.TravelsIndependently = true;
        course.Expenses.Add(new CarExpense { PayerId = leader.Id, Kilometers = 120 }); // 60.–

        var s = SettlementCalculator.Compute(course);

        Assert.All(new[] { a, b, c }, p => Assert.Equal(20m, s.Balances.Single(x => x.Person == p).Share));
    }

    // ----- Section reimburses the leaders (Neuchâtel, webinar "Défraiement des CdC et adjoint.e.s", 23.11.2026) -----

    /// <summary>Builds a course of the built-in Neuchâtel section: a main leader, a deputy (optional) and participants.</summary>
    /// <param name="participants">The number of participants.</param>
    /// <param name="withDeputy">Whether the course has a deputy leader.</param>
    /// <param name="days">The number of days of the course.</param>
    /// <returns>The course, its main leader, its deputy (or null) and the participants.</returns>
    private static (Course course, Person main, Person? deputy, List<Person> participants) NeuchatelSample(
        int participants, bool withDeputy, int days)
    {
        var main = new Person { Name = "CdC", IsLeader = true };
        var deputy = withDeputy ? new Person { Name = "Adjoint", IsLeader = true } : null;
        var others = Enumerable.Range(1, participants).Select(i => new Person { Name = "P" + i }).ToList();
        var course = new Course
        {
            Date = new DateTime(2026, 7, 4),
            EndDate = days > 1 ? new DateTime(2026, 7, 4).AddDays(days - 1) : null,
            Parameters = SectionPresets.Create().Single(x => x.Name == SectionPresets.NeuchatelName).Parameters,
            People = [main, .. deputy is null ? Array.Empty<Person>() : [deputy], .. others],
        };
        return (course, main, deputy, others);
    }

    /// <summary>
    /// Webinar example "Weissmies": 4 participants, a leader and a deputy, 2 days, 1 night, public transport.
    /// Claim: 2 × (43.20 + 42 + 70) = 310.40 − 4 × 2 × 5 = 270.40; the deputy gets 155.20; no Casco without cars.
    /// </summary>
    [Fact]
    public void Section_mode_weissmies_example()
    {
        var (course, main, deputy, participants) = NeuchatelSample(4, withDeputy: true, days: 2);
        foreach (var leader in new[] { main, deputy! })
        {
            course.Expenses.Add(new LeaderPublicTransportExpense { PayerId = leader.Id, Amount = 43.20m });
            course.Expenses.Add(new LeaderPublicTransportExpense { PayerId = leader.Id, Amount = 42m });
            course.Expenses.Add(new LeaderOvernightExpense { PayerId = leader.Id, Nights = 1, PricePerNight = 95m });
        }

        var s = SettlementCalculator.Compute(course);

        var claim = Assert.IsType<SectionClaim>(s.Claim);
        Assert.Equal(main, claim.MainLeader);
        Assert.Equal(310.40m, claim.LeadersCosts);
        Assert.Equal(40m, claim.Contributions);
        Assert.Equal(0m, claim.Casco);
        Assert.Equal(270.40m, claim.Balance);
        Assert.Equal(155.20m, claim.Leaders.Single(l => l.Leader == deputy).Total);
        // Within the group, each participant only owes the contribution of 2 days to the main leader.
        Assert.All(participants, x => Assert.Equal(10m, s.Balances.Single(b => b.Person == x).Share));
        Assert.Equal(0m, s.Balances.Single(b => b.Person == deputy).Share);
        Assert.All(s.Transfers, t => Assert.Equal(main, t.To));
    }

    /// <summary>
    /// Webinar example "Mariannehubel": 6 participants, a leader and a deputy, 1 day, 2 cars of 226 km (113.– each).
    /// Everyone pays 28.25 for the cars; claim: 56.50 − 30 (contributions) − 8 (Casco) = 18.50.
    /// </summary>
    [Fact]
    public void Section_mode_mariannehubel_example()
    {
        var (course, main, deputy, participants) = NeuchatelSample(6, withDeputy: true, days: 1);
        course.Expenses.Add(new CarExpense { PayerId = participants[0].Id, Kilometers = 226 });
        course.Expenses.Add(new CarExpense { PayerId = participants[1].Id, Kilometers = 226 });

        var s = SettlementCalculator.Compute(course);

        var claim = Assert.IsType<SectionClaim>(s.Claim);
        Assert.Equal(28.25m, claim.Leaders.Single(l => l.Leader == main).Car);
        Assert.Equal(28.25m, claim.Leaders.Single(l => l.Leader == deputy).Car);
        Assert.Equal(30m, claim.Contributions);
        Assert.Equal(8m, claim.Casco);
        Assert.Equal(18.50m, claim.Balance);
        // A participant who does not drive owes 28.25 (car) + 5 (contribution) + 1 (Casco).
        Assert.Equal(34.25m, s.Balances.Single(b => b.Person == participants[2]).Share);
        // The leaders owe their car share and their Casco within the group, then claim the car share from the section.
        Assert.Equal(29.25m, s.Balances.Single(b => b.Person == deputy).Share);
        Assert.Equal(0m, s.Balances.Sum(b => b.Net));
    }

    /// <summary>
    /// Webinar example "Alpiglemäre": 6 participants, a leader without deputy, 1 day, 2 cars of 142 km (71.– each).
    /// 142 / 7 = 20.29 per person (the webinar rounds it to 21); claim: 20.29 − 30 − 7 = −16.71, paid by the leader.
    /// </summary>
    [Fact]
    public void Section_mode_alpiglemare_example()
    {
        var (course, main, _, participants) = NeuchatelSample(6, withDeputy: false, days: 1);
        course.Expenses.Add(new CarExpense { PayerId = main.Id, Kilometers = 142 });
        course.Expenses.Add(new CarExpense { PayerId = participants[0].Id, Kilometers = 142 });

        var s = SettlementCalculator.Compute(course);

        var claim = Assert.IsType<SectionClaim>(s.Claim);
        Assert.Single(claim.Leaders);
        Assert.Equal(20.29m, Math.Round(claim.Leaders[0].Car, 2));
        Assert.Equal(37m, claim.Contributions + claim.Casco);
        Assert.Equal(-16.71m, Math.Round(claim.Balance, 2));
        Assert.Equal(-17m, Money.Round(claim.Balance, 1m)); // with the section's rounding to the franc
    }

    /// <summary>Overnight stays use the section's flat rate and are limited per person (Neuchâtel art. 6.2).</summary>
    [Fact]
    public void Section_mode_overnight_flat_rate_is_limited_per_person()
    {
        var (course, main, _, _) = NeuchatelSample(3, withDeputy: false, days: 7);
        course.Expenses.Add(new LeaderOvernightExpense { PayerId = main.Id, Nights = 6, PricePerNight = 30m }); // 6 × 70 = 420

        var s = SettlementCalculator.Compute(course);

        var leader = Assert.IsType<SectionClaim>(s.Claim).Leaders.Single();
        Assert.Equal(350m, leader.Overnight);
        Assert.True(leader.OvernightCapped);
        // The leaders' costs are not shared by the group: the total only has the contributions (3 × 7 × 5).
        Assert.Equal(105m, s.Total);
    }

    /// <summary>Without the technical course flag, participants owe no contribution; autonomous participants pay no car nor Casco.</summary>
    [Fact]
    public void Section_mode_without_contribution_and_with_autonomous_participant()
    {
        var (course, main, _, participants) = NeuchatelSample(3, withDeputy: false, days: 1);
        course.ParticipantContribution = false;
        participants[2].TravelsIndependently = true;
        course.Expenses.Add(new CarExpense { PayerId = main.Id, Kilometers = 120 }); // 60.– for 3 riders

        var s = SettlementCalculator.Compute(course);

        var claim = Assert.IsType<SectionClaim>(s.Claim);
        Assert.Equal(0m, claim.Contributions);
        Assert.Equal(20m, claim.Leaders.Single().Car);
        Assert.Equal(3m, claim.Casco); // only the people who rode in the cars
        Assert.Equal(0m, s.Balances.Single(b => b.Person == participants[2]).Share);
        Assert.Equal(21m, s.Balances.Single(b => b.Person == participants[0]).Share);
    }

    /// <summary>
    /// The Casco also applies when the participants share the leaders' costs: everyone who rode in the cars pays it
    /// to the main leader, and there is no claim to the section.
    /// </summary>
    [Fact]
    public void Casco_applies_without_section_reimbursement()
    {
        var (course, leader, a, b, c) = Sample();
        course.Parameters.CascoPerPerson = 1m;
        c.TravelsIndependently = true;
        course.Expenses.Add(new CarExpense { PayerId = a.Id, Kilometers = 120 }); // 60.–

        var s = SettlementCalculator.Compute(course);

        Assert.Null(s.Claim);
        Assert.Equal(3m, s.Casco); // leader, A and B rode in the car; C came on their own
        Assert.Equal(leader, s.MainLeader);
        Assert.Equal(3m, s.Balances.Single(x => x.Person == leader).Paid);
        Assert.Equal(0m, Math.Round(s.Balances.Sum(x => x.Net), 2)); // thirds leave a residue of 1e-28
    }

    /// <summary>The built-in sections carry the settings of their rules.</summary>
    [Fact]
    public void Presets_have_the_rules_of_each_section()
    {
        var presets = SectionPresets.Create();

        var yverdon = presets.Single(x => x.Name == SectionPresets.YverdonName).Parameters;
        Assert.False(yverdon.SectionReimbursesLeaders);
        Assert.False(yverdon.LeadersShareCarCosts);
        Assert.Equal(0m, yverdon.CascoPerPerson);

        var neuchatel = presets.Single(x => x.Name == SectionPresets.NeuchatelName).Parameters;
        Assert.True(neuchatel.SectionReimbursesLeaders);
        Assert.Equal((0.50m, 5m, 1m, 70m, 350m),
            (neuchatel.RatePerKm, neuchatel.ContributionPerDay, neuchatel.CascoPerPerson, neuchatel.OvernightFlatRate, neuchatel.MaxOvernightPerPerson));
        var morges = presets.Single(x => x.Name == SectionPresets.MorgesName).Parameters;
        Assert.False(morges.SectionReimbursesLeaders);
        Assert.False(morges.LeadersShareCarCosts);
        Assert.True(morges.AutonomousShareLeadersCarCosts);
        Assert.True(morges.LeadersShareGuideCosts);
        Assert.Equal(0.70m, morges.RatePerKm);
        Assert.Equal(presets.Count, presets.Select(x => x.Id).Distinct().Count());
    }

    /// <summary>
    /// Morges (art. 1.1.2 and section decisions): the participants share the leader's car and lift tickets, and the
    /// leader pays a share of the guide. Car 60 km × 0.70 = 42.– and lift 24.– split among the 3 participants
    /// (14.– + 8.–); guide 240.– split among the 4 people (60.–).
    /// </summary>
    [Fact]
    public void Morges_participants_pay_leader_travel_and_everyone_shares_the_guide()
    {
        var (course, leader, a, b, c) = Sample();
        course.Parameters = SectionPresets.Create().Single(x => x.Name == SectionPresets.MorgesName).Parameters;
        course.Expenses.Add(new CarExpense { PayerId = leader.Id, Kilometers = 60 });
        course.Expenses.Add(new LeaderLiftExpense { PayerId = leader.Id, Amount = 24m });
        course.Expenses.Add(new GuideExpense { PayerId = a.Id, Amount = 240m });

        var s = SettlementCalculator.Compute(course);

        Assert.Equal(306m, s.Total);
        Assert.Equal(60m, s.Balances.Single(x => x.Person == leader).Share);
        Assert.All(new[] { a, b, c }, p => Assert.Equal(82m, s.Balances.Single(x => x.Person == p).Share));
        Assert.Equal(0m, s.Balances.Sum(x => x.Net));
    }

    /// <summary>
    /// When payments go through the main leader, every debtor pays the leader and the leader pays back every creditor,
    /// instead of the participants paying each other.
    /// </summary>
    [Fact]
    public void Payments_through_leader_route_every_transfer_via_the_main_leader()
    {
        var (course, leader, a, b, c) = Sample();
        course.Parameters.RoundingStep = 0m;
        // A drives (120 km × 0.50 = 60.–), B pays the guide (90.–): each participant owes 50.–.
        course.Expenses.Add(new CarExpense { PayerId = a.Id, Kilometers = 120 });
        course.Expenses.Add(new GuideExpense { PayerId = b.Id, Amount = 90m });
        course.PaymentsThroughLeader = true;

        var s = SettlementCalculator.Compute(course);

        Assert.True(s.PaymentsThroughLeader);
        Assert.All(s.Transfers, t => Assert.True(t.From == leader || t.To == leader));
        Assert.Equal([(c, leader, 50m), (leader, b, 40m), (leader, a, 10m)],
            s.Transfers.Select(t => (t.From, t.To, t.Amount)));
    }

    /// <summary>Without a leader, the option is ignored and the participants pay each other directly.</summary>
    [Fact]
    public void Payments_through_leader_is_ignored_without_leader()
    {
        var a = new Person { Name = "A" };
        var b = new Person { Name = "B" };
        var course = new Course { People = [a, b], PaymentsThroughLeader = true };
        course.Expenses.Add(new CarExpense { PayerId = a.Id, Kilometers = 100 }); // 50.–

        var s = SettlementCalculator.Compute(course);

        Assert.False(s.PaymentsThroughLeader);
        Assert.Equal((b, a, 25m), s.Transfers.Single() is var t ? (t.From, t.To, t.Amount) : default);
    }

    // ----- Shared expenses (meals, café…), outside the tour rules -----

    /// <summary>
    /// A shared expense is split in equal parts among the people it was for, leaders included, and settled with the
    /// course costs in one list of transfers.
    /// </summary>
    [Fact]
    public void Shared_expense_is_split_equally_and_settled_with_the_course()
    {
        var (course, leader, a, b, c) = Sample();
        course.Parameters.RoundingStep = 0m;
        // Leader's car: 60.– split among A, B, C (20.– each). A pays the meal of the leader, A and B: 84.– (28.– each).
        course.Expenses.Add(new CarExpense { PayerId = leader.Id, Kilometers = 120 });
        course.SharedExpenses.Add(new SharedExpense
        {
            Label = "Repas", Amount = 84m, PayerId = a.Id, ForIds = [leader.Id, a.Id, b.Id],
        });

        var s = SettlementCalculator.Compute(course);

        var line = Assert.Single(s.SharedLines);
        Assert.Equal(84m, line.Amount);
        Assert.Equal(a, line.Payer);
        Assert.Equal([leader, a, b], line.Members);
        Assert.Equal(28m, line.PerMember);
        Assert.Equal(84m, s.SharedTotal);
        // The course costs are unchanged.
        Assert.Equal(60m, s.Total);
        Assert.Equal(20m, s.Balances.Single(x => x.Person == a).Share);
        Assert.Equal(28m, s.Balances.Single(x => x.Person == leader).SharedShare);
        // Leader: +60 − 28 = +32; A: −20 + 84 − 28 = +36; B: −20 − 28 = −48; C: −20.
        Assert.Equal([32m, 36m, -48m, -20m], s.Balances.Select(x => x.Net));
        Assert.Empty(s.SharedTransfers);
        Assert.Equal(0m, s.Transfers.Where(t => t.To == leader).Sum(t => t.Amount) - 32m);
        Assert.Equal(0m, s.Transfers.Where(t => t.To == a).Sum(t => t.Amount) - 36m);
    }

    /// <summary>Shared expenses never count in the claim to the section or in the contributions (Neuchâtel art. 6, 8, 9).</summary>
    [Fact]
    public void Shared_expense_stays_out_of_the_section_claim()
    {
        var (course, main, _, participants) = NeuchatelSample(4, withDeputy: false, days: 2);
        course.Expenses.Add(new LeaderOvernightExpense { PayerId = main.Id, Nights = 1, PricePerNight = 95m });
        var before = SettlementCalculator.Compute(course).Claim!.Balance;
        course.SharedExpenses.Add(new SharedExpense
        {
            Label = "Cafés", Amount = 18.50m, PayerId = main.Id, ForIds = [main.Id, .. participants.Select(x => x.Id)],
        });

        var s = SettlementCalculator.Compute(course);

        Assert.Equal(before, s.Claim!.Balance);
        Assert.DoesNotContain(s.Lines, l => l.Amount == 18.50m);
        Assert.Equal(3.70m, s.Balances.Single(x => x.Person == participants[0]).SharedShare);
    }

    /// <summary>
    /// When the course costs go through the main leader, the shared expenses are settled directly between people,
    /// in their own list of transfers.
    /// </summary>
    [Fact]
    public void Shared_expenses_are_settled_apart_when_payments_go_through_the_leader()
    {
        var (course, leader, a, b, c) = Sample();
        course.Parameters.RoundingStep = 0m;
        course.PaymentsThroughLeader = true;
        course.Expenses.Add(new GuideExpense { PayerId = a.Id, Amount = 90m }); // 30.– each for A, B, C
        course.SharedExpenses.Add(new SharedExpense { Label = "Bière", Amount = 10m, PayerId = b.Id, ForIds = [b.Id, c.Id] });

        var s = SettlementCalculator.Compute(course);

        Assert.Equal([(b, leader, 30m), (c, leader, 30m), (leader, a, 60m)],
            s.Transfers.Select(t => (t.From, t.To, t.Amount)).OrderBy(t => t.Amount).ThenBy(t => t.From.Name));
        Assert.Equal((c, b, 5m), s.SharedTransfers.Single() is var t ? (t.From, t.To, t.Amount) : default);
    }

    /// <summary>
    /// A person removed from the course drops out of the shared expense; an expense whose payer is gone, or that is
    /// for nobody, is listed with a warning and left out of the balances.
    /// </summary>
    [Fact]
    public void Shared_expense_with_removed_people_or_nobody_is_flagged()
    {
        var (course, leader, a, b, _) = Sample();
        var gone = Guid.NewGuid();
        course.SharedExpenses.Add(new SharedExpense { Label = "Pique-nique", Amount = 30m, PayerId = a.Id, ForIds = [a.Id, b.Id, gone] });
        course.SharedExpenses.Add(new SharedExpense { Label = "Thé", Amount = 8m, PayerId = gone, ForIds = [a.Id] });
        course.SharedExpenses.Add(new SharedExpense { Label = "Vide", Amount = 5m, PayerId = leader.Id, ForIds = [] });
        course.SharedExpenses.Add(new SharedExpense { Label = "Zéro", Amount = 0m, PayerId = a.Id, ForIds = [a.Id] });

        var s = SettlementCalculator.Compute(course);

        Assert.Equal(3, s.SharedLines.Count);
        Assert.Equal(15m, s.SharedLines[0].PerMember);
        Assert.Null(s.SharedLines[1].Payer);
        Assert.Empty(s.SharedLines[2].Members);
        Assert.Contains(SettlementWarning.SharedExpenseIncomplete, s.Warnings);
        Assert.Equal(15m, s.Balances.Single(x => x.Person == b).SharedShare);
        Assert.Equal(0m, s.Balances.Single(x => x.Person == leader).SharedPaid);
        Assert.Equal(0m, s.Balances.Sum(x => x.Net));
    }

    /// <summary>A course saved before shared expenses existed reads with an empty list.</summary>
    [Fact]
    public void Old_course_file_has_no_shared_expenses()
    {
        var course = JsonSerializer.Deserialize<Course>("""{"Title":"Ancienne","People":[],"Expenses":[]}""")!;

        Assert.Empty(course.SharedExpenses);
    }
}
