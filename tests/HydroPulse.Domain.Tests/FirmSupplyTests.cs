using HydroPulse.Domain.Engineering;
using Xunit;

namespace HydroPulse.Domain.Tests;

public class FirmSupplyTests
{
    private static readonly WeatherSeries Weather = TestWeather.Year();
    private static ScenarioConfig Plant() => TestWeather.WindPlant(OperatingMode.OffGrid);

    /// <summary>A firm demand equal to a fraction of what the plant produces on average without any delivery requirement.</summary>
    private static double Demand(double fractionOfAverage)
    {
        var free = ScenarioRunner.Run(Plant(), Weather);
        return free.Year1.HydrogenTonnes * 1000.0 / Weather.Samples.Count * fractionOfAverage;
    }

    private static ScenarioResult Firm(double demand, double storageKg) =>
        ScenarioRunner.Run(Plant() with { Supply = new SupplyParameters { FirmDemandKgPerHour = demand, StorageCapacityKg = storageKg } }, Weather);

    [Fact]
    public void WithoutFirmDemand_NothingChanges_AndThereIsNoSupplySummary()
    {
        var r = ScenarioRunner.Run(Plant(), Weather);
        Assert.Null(r.Supply);
        Assert.Equal(0.0, r.Finance.Breakdown!.Storage);
    }

    [Fact]
    public void FirmSupply_NeverDeliversMoreThanDemandOrProduction()
    {
        double demand = Demand(0.8);
        var r = Firm(demand, storageKg: 0.0);

        Assert.NotNull(r.Supply);
        Assert.InRange(r.Supply!.Reliability, 0.0, 1.0);
        Assert.True(r.Supply.DeliveredTonnes * 1000.0 <= demand * Weather.Samples.Count + 1e-6);
        Assert.True(r.Supply.DeliveredTonnes <= r.Year1.HydrogenTonnes + 1e-9);
    }

    [Fact]
    public void WithoutStorage_ProductionAboveDemandIsTurnedDown()
    {
        double demand = Demand(0.5);
        var r = Firm(demand, storageKg: 0.0);

        Assert.True(r.Year1.HydrogenTonnes * 1000.0 <= demand * Weather.Samples.Count + 1e-6);
        Assert.True(r.Supply!.TankFullCurtailedMwh > 0);
    }

    [Fact]
    public void MoreStorage_NeverLowersReliability()
    {
        double demand = Demand(0.8);
        double none = Firm(demand, 0.0).Supply!.Reliability;
        double day = Firm(demand, demand * 24).Supply!.Reliability;
        double week = Firm(demand, demand * 168).Supply!.Reliability;

        Assert.True(day >= none - 1e-9);
        Assert.True(week >= day - 1e-9);
        Assert.True(week > none);
    }

    [Fact]
    public void StorageCapex_IsAddedToTotalCapex_IncludingTheOtherCapexShare()
    {
        double demand = Demand(0.8);
        var small = Firm(demand, 100.0);
        var large = Firm(demand, 1100.0);

        var f = Plant().Finance;
        double expected = 1000.0 * new SupplyParameters().StorageCapexUsdPerKg * (1.0 + f.OtherCapexFraction);
        Assert.Equal(expected, large.Finance.TotalCapexUsd - small.Finance.TotalCapexUsd, 6);
        Assert.True(large.Finance.Breakdown!.Storage > small.Finance.Breakdown!.Storage);
    }

    [Fact]
    public void LifetimeHydrogen_IsTheDeliveredAmount()
    {
        // A small demand with a full tank to start and a large tank is always met, so every year delivers demand x hours.
        double demand = Demand(0.2);
        var cfg = Plant() with
        {
            Supply = new SupplyParameters { FirmDemandKgPerHour = demand, StorageCapacityKg = demand * 168, InitialInventoryFraction = 1.0 }
        };
        var r = ScenarioRunner.Run(cfg, Weather);

        Assert.Equal(1.0, r.Supply!.Reliability, 9);
        double expectedTonnes = demand * Weather.Samples.Count * 20.0 / 1000.0;
        Assert.Equal(expectedTonnes, r.Finance.LifetimeHydrogenTonnes, 6);
    }

    [Fact]
    public void FirmDemand_MustBePositive()
    {
        var cfg = Plant() with { Supply = new SupplyParameters { FirmDemandKgPerHour = 0.0 } };
        Assert.Throws<ArgumentException>(() => ScenarioRunner.Run(cfg, Weather));
    }

    [Fact]
    public void SweepStorage_ReportsOnePointPerTankSize_AndNullWhenTheTargetCannotBeMet()
    {
        double demand = Demand(0.8);
        var ratios = new[] { 1.0, 2.0 };

        var impossible = ScenarioAnalysis.SweepStorage(Plant(), Weather, demand, new[] { 0.0, 24.0 }, ratios, minReliability: 2.0);
        Assert.Equal(2, impossible.Count);
        Assert.All(impossible, p => Assert.Null(p.LcohUsdPerKg));
        Assert.Null(ScenarioAnalysis.BestStorage(impossible));

        var easy = ScenarioAnalysis.SweepStorage(Plant(), Weather, demand, new[] { 0.0, 24.0 }, ratios, minReliability: 0.0);
        Assert.All(easy, p => Assert.NotNull(p.LcohUsdPerKg));
        Assert.NotNull(ScenarioAnalysis.BestStorage(easy));
        Assert.Equal(demand * 24.0, easy[1].StorageKg, 9);
    }

    [Fact]
    public void SweepStorage_RejectsBadInputs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ScenarioAnalysis.SweepStorage(Plant(), Weather, 0.0, new[] { 0.0 }, new[] { 1.0 }, 0.9));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ScenarioAnalysis.SweepStorage(Plant(), Weather, 10.0, new[] { -1.0 }, new[] { 1.0 }, 0.9));
    }
}
