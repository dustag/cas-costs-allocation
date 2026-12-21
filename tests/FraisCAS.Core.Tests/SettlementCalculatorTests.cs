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

    /// <summary>By default (art. 8.3), car costs are split among participants only.</summary>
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

    /// <summary>The overnight price is capped per night (art. 8.4).</summary>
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

    /// <summary>Transfers are rounded to the default step of 5 centimes.</summary>
    [Fact]
    public void Transfers_are_rounded_to_five_centimes()
    {
        var (course, leader, _, _, _) = Sample();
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
}
