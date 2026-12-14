using HydroPulse.Domain.Engineering;
using Xunit;

namespace HydroPulse.Domain.Tests;

public class StorageInventoryBalanceTests
{
    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(1.0)]
    public void FirstYear_ProductionAndOpeningInventoryBoundDelivery(double openingFraction)
    {
        var weather = TestWeather.Year();
        var cfg = TestWeather.WindPlant(OperatingMode.OffGrid);
        const double capacityKg = 120;
        const double demandKgPerHour = 5;
        cfg = cfg with
        {
            Finance = cfg.Finance with { ProjectLifetimeYears = 1 },
            Supply = new SupplyParameters
            {
                FirmDemandKgPerHour = demandKgPerHour,
                StorageCapacityKg = capacityKg,
                InitialInventoryFraction = openingFraction
            }
        };

        var result = ScenarioRunner.Run(cfg, weather);
        var supply = result.Supply!;
        double producedKg = result.Year1.HydrogenTonnes * 1000;
        double deliveredKg = supply.DeliveredTonnes * 1000;
        double openingKg = capacityKg * openingFraction;
        double demandKg = demandKgPerHour * weather.Samples.Count;

        // Current model assumes no storage losses; closing inventory is inferred.
        double closingKg = openingKg + producedKg - deliveredKg;
        Assert.InRange(closingKg, -1e-6, capacityKg + 1e-6);
        Assert.InRange(deliveredKg, 0, demandKg + 1e-6);
        Assert.InRange(Math.Abs(demandKg - deliveredKg - supply.UnservedTonnes * 1000), 0, 1e-6);
        Assert.InRange(Math.Abs(supply.Reliability - deliveredKg / demandKg), 0, 1e-9);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(1.0)]
    public void FirstYear_ZeroStorageCapacityConservesHydrogen(double openingFraction)
    {
        var weather = TestWeather.Year();
        var cfg = TestWeather.WindPlant(OperatingMode.OffGrid);
        const double demandKgPerHour = 5;
        cfg = cfg with
        {
            Finance = cfg.Finance with { ProjectLifetimeYears = 1 },
            Supply = new SupplyParameters
            {
                FirmDemandKgPerHour = demandKgPerHour,
                StorageCapacityKg = 0,
                InitialInventoryFraction = openingFraction
            }
        };

        var result = ScenarioRunner.Run(cfg, weather);
        var supply = result.Supply!;
        double producedKg = result.Year1.HydrogenTonnes * 1000;
        double deliveredKg = supply.DeliveredTonnes * 1000;
        double demandKg = demandKgPerHour * weather.Samples.Count;

        Assert.InRange(Math.Abs(producedKg - deliveredKg), 0, 1e-6);
        Assert.InRange(deliveredKg, 0, demandKg + 1e-6);
        Assert.InRange(Math.Abs(demandKg - deliveredKg - supply.UnservedTonnes * 1000), 0, 1e-6);
    }
}
