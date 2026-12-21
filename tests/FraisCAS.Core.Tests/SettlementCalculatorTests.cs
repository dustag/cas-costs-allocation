using System.Text.Json;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;

namespace FraisCAS.Core.Tests;

public class SettlementCalculatorTests
{
    private static (Course course, Person leader, Person a, Person b, Person c) Sample()
    {
        var leader = new Person { Name = "Chef", IsLeader = true };
        var a = new Person { Name = "A" };
        var b = new Person { Name = "B" };
        var c = new Person { Name = "C" };
        var course = new Course { People = [leader, a, b, c] };
        return (course, leader, a, b, c);
    }

    [Fact]
    public void Car_costs_are_split_among_participants_only_by_default()
    {
        var (course, leader, a, b, c) = Sample();
        // Voiture du chef : 120 km × 0.50 = 60.–, répartis sur 3 participants = 20.– chacun.
        course.Expenses.Add(new CarExpense { PayerId = leader.Id, Kilometers = 120 });

        var s = SettlementCalculator.Compute(course);

        Assert.Equal(60m, s.Total);
        Assert.Equal(0m, s.Balances.Single(x => x.Person == leader).Share);
        Assert.All(new[] { a, b, c }, p => Assert.Equal(20m, s.Balances.Single(x => x.Person == p).Share));
        Assert.Equal(3, s.Transfers.Count);
        Assert.All(s.Transfers, t => { Assert.Equal(leader, t.To); Assert.Equal(20m, t.Amount); });
    }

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

    [Fact]
    public void Transfers_are_rounded_to_five_centimes()
    {
        var (course, leader, _, _, _) = Sample();
        course.Expenses.Add(new LeaderPublicTransportExpense { PayerId = leader.Id, Amount = 50m }); // 16.666… chacun

        var s = SettlementCalculator.Compute(course);

        Assert.All(s.Transfers, t => Assert.Equal(16.65m, t.Amount));
    }

    [Fact]
    public void Several_payers_are_netted_with_minimal_transfers()
    {
        var (course, leader, a, b, c) = Sample();
        course.Expenses.Add(new CarExpense { PayerId = a.Id, Kilometers = 180 });      // 90.–
        course.Expenses.Add(new CarExpense { PayerId = leader.Id, Kilometers = 60 });  // 30.–
        course.Expenses.Add(new GuideExpense { PayerId = b.Id, Amount = 300m });        // 300.–
        // Total 420.– / 3 participants = 140.– chacun.

        var s = SettlementCalculator.Compute(course);

        Assert.Equal(420m, s.Total);
        Assert.Equal(-50m, s.Balances.Single(x => x.Person == a).Net);
        Assert.Equal(160m, s.Balances.Single(x => x.Person == b).Net);
        Assert.Equal(-140m, s.Balances.Single(x => x.Person == c).Net);
        Assert.Equal(30m, s.Balances.Single(x => x.Person == leader).Net);
        Assert.True(s.Transfers.Count <= 3);
        Assert.Equal(190m, s.Transfers.Sum(t => t.Amount));
    }

    [Fact]
    public void Expense_without_payer_is_reported()
    {
        var (course, _, _, _, _) = Sample();
        course.Expenses.Add(new OtherExpense { Label = "Corde", Amount = 30m });

        var s = SettlementCalculator.Compute(course);

        Assert.Contains(SettlementWarning.ExpenseWithoutPayer, s.Warnings);
        Assert.Empty(s.Transfers);
    }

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

    [Theory]
    [InlineData("12,50", "12.5")]
    [InlineData("1'234.05", "1234.05")]
    [InlineData("CHF 7", "7")]
    public void Money_parses_swiss_inputs(string text, string expected)
    {
        Assert.True(Money.TryParse(text, out var v));
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), v);
    }
}
