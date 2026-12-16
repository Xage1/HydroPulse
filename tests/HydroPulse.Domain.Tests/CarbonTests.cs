using HydroPulse.Domain.Engineering;
using Xunit;

namespace HydroPulse.Domain.Tests;

public class CarbonTests
{
    private static readonly WeatherSeries Weather = TestWeather.Year();

    private static ScenarioConfig Grid(MatchingPolicy m, double factor = 0.5) =>
        TestWeather.WindPlant(OperatingMode.GridConnected) with
        {
            Matching = m,
            Grid = new GridParameters { EmissionFactorKgCo2PerKwh = factor }
        };

    [Fact]
    public void EuThreshold_IsTheArithmeticOfTheDelegatedActValues() =>
        Assert.Equal(3.384, CarbonThresholds.EuMaxKgCo2PerKgH2, 3);

    [Fact]
    public void OffGrid_HasZeroEmissions()
    {
        var r = ScenarioRunner.Run(TestWeather.WindPlant(OperatingMode.OffGrid), Weather);
        Assert.Equal(0.0, r.Carbon!.AccountedKgCo2PerKgH2);
        Assert.Equal(0.0, r.Carbon.PhysicalKgCo2PerKgH2);
        Assert.True(r.Carbon.MeetsThresholdAccounted);
    }

    [Fact]
    public void HourlyMatching_ImportsNothing_SoEmissionsAreZero()
    {
        var r = ScenarioRunner.Run(Grid(MatchingPolicy.Hourly), Weather);
        Assert.Equal(0.0, r.Carbon!.PhysicalKgCo2PerKgH2);
    }

    [Fact]
    public void NoMatching_AccountsEveryImportedKwhAtTheGridFactor()
    {
        var r = ScenarioRunner.Run(Grid(MatchingPolicy.None, factor: 0.5), Weather);
        double expected = r.Year1.GridImportMwh * 1000.0 * 0.5 / (r.Year1.HydrogenTonnes * 1000.0);
        Assert.Equal(expected, r.Carbon!.AccountedKgCo2PerKgH2, 6);
        Assert.Equal(r.Carbon.AccountedKgCo2PerKgH2, r.Carbon.PhysicalKgCo2PerKgH2, 9);
    }

    [Fact]
    public void MonthlyMatching_AccountsZero_ButPhysicalGridEmissionsRemain()
    {
        var r = ScenarioRunner.Run(Grid(MatchingPolicy.Monthly, factor: 0.5), Weather);
        Assert.Equal(0.0, r.Carbon!.AccountedKgCo2PerKgH2);
        if (r.Year1.GridImportMwh > 0) Assert.True(r.Carbon.PhysicalKgCo2PerKgH2 > 0.0);
    }

    [Fact]
    public void Emissions_ScaleLinearlyWithTheGridFactor()
    {
        var a = ScenarioRunner.Run(Grid(MatchingPolicy.None, 0.2), Weather).Carbon!.AccountedKgCo2PerKgH2;
        var b = ScenarioRunner.Run(Grid(MatchingPolicy.None, 0.4), Weather).Carbon!.AccountedKgCo2PerKgH2;
        Assert.Equal(2.0 * a, b, 6);
    }

    [Fact]
    public void DirtyGrid_FailsTheThreshold_CleanGridPasses()
    {
        var dirty = ScenarioRunner.Run(Grid(MatchingPolicy.None, 50.0), Weather).Carbon!;
        var clean = ScenarioRunner.Run(Grid(MatchingPolicy.None, 0.0), Weather).Carbon!;
        Assert.True(dirty.AccountedKgCo2PerKgH2 > clean.AccountedKgCo2PerKgH2);
        Assert.False(dirty.MeetsThresholdAccounted);
        Assert.True(clean.MeetsThresholdAccounted);
    }
}
