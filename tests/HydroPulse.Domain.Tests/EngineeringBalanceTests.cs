using HydroPulse.Domain.Engineering;
using Xunit;

namespace HydroPulse.Domain.Tests;

public class EngineeringBalanceTests
{
    [Theory]
    [InlineData(OperatingMode.OffGrid, MatchingPolicy.Hourly, false)]
    [InlineData(OperatingMode.GridConnected, MatchingPolicy.None, false)]
    [InlineData(OperatingMode.GridConnected, MatchingPolicy.Monthly, false)]
    [InlineData(OperatingMode.GridConnected, MatchingPolicy.Hourly, false)]
    [InlineData(OperatingMode.OffGrid, MatchingPolicy.Hourly, true)]
    [InlineData(OperatingMode.GridConnected, MatchingPolicy.None, true)]
    [InlineData(OperatingMode.GridConnected, MatchingPolicy.Monthly, true)]
    [InlineData(OperatingMode.GridConnected, MatchingPolicy.Hourly, true)]
    public void AnnualEnergyBalance_Closes(OperatingMode mode, MatchingPolicy matching, bool firm)
    {
        var cfg = TestWeather.WindPlant(mode, matching);
        cfg = cfg with
        {
            Finance = cfg.Finance with { ProjectLifetimeYears = 1 },
            Supply = firm ? new SupplyParameters
            {
                FirmDemandKgPerHour = 5,
                StorageCapacityKg = 120
            } : new SupplyParameters()
        };
        var result = ScenarioRunner.Run(cfg, TestWeather.Year());
        var y = result.Year1;
        double input = y.RenewableGenerationMwh + y.GridImportMwh;
        double output = y.ElectrolyzerEnergyMwh + y.CompressionEnergyMwh
                      + y.GridExportMwh + y.CurtailedMwh;
        // Tank-full curtailment is diagnostic, not an additional energy sink.
        Assert.InRange(Math.Abs(input - output), 0, 1e-6 * Math.Max(1, input));
        if (firm)
        {
            // With zero opening inventory and no modeled losses, the difference
            // between production and delivery is bounded by tank capacity.
            double inferredClosingKg = (y.HydrogenTonnes - result.Supply!.DeliveredTonnes) * 1000;
            Assert.InRange(inferredClosingKg, -1e-6, cfg.Supply.StorageCapacityKg + 1e-6);
        }
    }
}
