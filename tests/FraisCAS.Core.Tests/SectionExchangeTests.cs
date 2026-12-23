using FraisCAS.Core.Models;
using FraisCAS.Core.Services;

namespace FraisCAS.Core.Tests;

/// <summary>Unit tests for <see cref="SectionExchange"/> (export and import of a section).</summary>
public class SectionExchangeTests
{
    /// <summary>An exported section is read back with the same name and parameters, but a new identifier.</summary>
    [Fact]
    public void Exported_section_round_trips_with_a_new_id()
    {
        var section = SectionPresets.Create().First(s => s.Name == SectionPresets.NeuchatelName);
        section.Parameters.CascoPerPerson = 1.5m;

        var copy = SectionExchange.Deserialize(SectionExchange.Serialize(section));

        Assert.Equal(section.Name, copy.Name);
        Assert.NotEqual(section.Id, copy.Id);
        Assert.Equivalent(section.Parameters, copy.Parameters);
    }

    /// <summary>The file does not carry the local identifier of the section.</summary>
    [Fact]
    public void Export_does_not_contain_the_local_id()
    {
        var section = new Section { Name = "Test" };
        Assert.DoesNotContain(section.Id.ToString(), SectionExchange.Serialize(section));
    }

    /// <summary>Members missing from an older file keep their default values.</summary>
    [Fact]
    public void Missing_parameters_keep_their_defaults()
    {
        var copy = SectionExchange.Deserialize("""{ "format": "fraiscas-section", "version": 1, "name": " Bulle ", "parameters": { "ratePerKm": 0.7 } }""");

        Assert.Equal("Bulle", copy.Name);
        Assert.Equal(0.7m, copy.Parameters.RatePerKm);
        Assert.Equal(new CostParameters().RoundingStep, copy.Parameters.RoundingStep);
    }

    /// <summary>Files that are not section files, or that would import wrong amounts, are refused.</summary>
    /// <param name="json">The content of the file.</param>
    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "title": "a course" }""")]
    [InlineData("""{ "format": "fraiscas-section", "version": 2, "name": "X" }""")]
    [InlineData("""{ "format": "fraiscas-section", "version": 1, "name": "  " }""")]
    [InlineData("""{ "format": "fraiscas-section", "version": 1, "name": "X", "parameters": { "ratePerKm": -1 } }""")]
    public void Invalid_files_are_refused(string json) =>
        Assert.Throws<FormatException>(() => SectionExchange.Deserialize(json));

    /// <summary>The file name is built from the section name, without characters that file systems refuse.</summary>
    [Fact]
    public void File_name_is_safe() =>
        Assert.Equal("Section La Dôle_Jura.json", SectionExchange.FileName("La Dôle/Jura", "Section"));
}
