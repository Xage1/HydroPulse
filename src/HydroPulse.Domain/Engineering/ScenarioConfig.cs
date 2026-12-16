namespace HydroPulse.Domain.Engineering;

public enum OperatingMode
{
    /// <summary>Islanded: the electrolyzer runs only on on-site renewable generation.</summary>
    OffGrid,

    /// <summary>Connected to the grid; <see cref="ScenarioConfig.Matching"/> decides how grid power may be used.</summary>
    GridConnected
}

/// <summary>
/// How grid-connected operation is matched to renewable generation.
/// None: import freely whenever the tariff is acceptable (hydrogen is not certifiable as renewable).
/// Monthly: grid import is limited to surplus renewable energy banked earlier in the same calendar month
///          (the EU RFNBO rule until 31 Dec 2029).
/// Hourly: consumption may not exceed the same hour's renewable generation (the EU rule from 1 Jan 2030),
///         so the grid never supplies energy for the electrolyzer.
/// Rules are under EU review; keep the policy a setting, not hard-coded behaviour.
/// </summary>
public enum MatchingPolicy
{
    None,
    Monthly,
    Hourly
}

/// <summary>All defaults are PLACEHOLDERS to be replaced with cited or customer values.</summary>
public sealed record FinancialParameters
{
    public double DiscountRate { get; init; } = 0.09;   // IEA: 8.5-9% for Kenyan utility solar (docs/SOURCES.md)
    public int ProjectLifetimeYears { get; init; } = 20;
    public double ElectrolyzerCapexUsdPerKw { get; init; } = 1800.0;   // between IEA China (500-1,100) and non-China (1,900-2,500)
    public double PvCapexUsdPerKwp { get; init; } = 800.0;
    public double WindCapexUsdPerKw { get; init; } = 1500.0;

    /// <summary>Compression, storage, water treatment, civil works as a fraction of electrolyzer + renewable capex.</summary>
    public double OtherCapexFraction { get; init; } = 0.10;

    public double OpexFractionOfCapexPerYear { get; init; } = 0.025;
    public double StackLifetimeHours { get; init; } = 80_000.0;

    /// <summary>Stack replacement cost as a fraction of electrolyzer capex.</summary>
    public double StackReplacementFraction { get; init; } = 0.30;

    public double WaterCostUsdPerM3 { get; init; } = 2.0;
}

public sealed record GridParameters
{
    public double ImportTariffUsdPerKwh { get; init; } = 0.12;

    /// <summary>With MatchingPolicy.None, grid power is imported only while the tariff is at or below this price.</summary>
    public double MaxImportPriceUsdPerKwh { get; init; } = 0.12;

    public double ExportPriceUsdPerKwh { get; init; } = 0.0;

    /// <summary>Network charge on banked renewable energy drawn back from the grid (Monthly policy).</summary>
    public double WheelingFeeUsdPerKwh { get; init; } = 0.02;

    public double MaxImportKw { get; init; } = 1_000_000_000.0;

    /// <summary>
    /// Optional off-peak energy price. When null the tariff is flat (<see cref="ImportTariffUsdPerKwh"/> at all hours).
    /// Off-peak hours are local clock hours [OffPeakStartHourLocal, OffPeakEndHourLocal), wrapping midnight.
    /// The hours are PLACEHOLDERS: take them from the buyer's tariff schedule.
    /// </summary>
    public double? OffPeakImportTariffUsdPerKwh { get; init; } = null;
    public int OffPeakStartHourLocal { get; init; } = 22;
    public int OffPeakEndHourLocal { get; init; } = 6;

    /// <summary>Weather timestamps are UTC; Kenya is UTC+3.</summary>
    public int LocalUtcOffsetHours { get; init; } = 3;

    /// <summary>Monthly demand charge on the highest hourly grid import of the month, in USD per kVA per month. 0 disables it.</summary>
    public double DemandChargeUsdPerKvaMonth { get; init; } = 0.0;

    public double PowerFactor { get; init; } = 0.95;

    /// <summary>
    /// Emission factor of grid electricity in kg CO2e per kWh. PLACEHOLDER: not sourced. Replace with the buyer's grid factor
    /// (for example a national or utility figure for the year of operation).
    /// </summary>
    public double EmissionFactorKgCo2PerKwh { get; init; } = 0.15;

    /// <summary>Lifecycle emissions of the on-site solar and wind in kg CO2e per kWh. 0 by default (equipment emissions ignored).</summary>
    public double OnsiteRenewableKgCo2PerKwh { get; init; } = 0.0;

    /// <summary>Energy price in force at the given UTC instant.</summary>
    public double TariffAt(DateTime utc)
    {
        if (OffPeakImportTariffUsdPerKwh is not { } off) return ImportTariffUsdPerKwh;
        int h = ((utc.Hour + LocalUtcOffsetHours) % 24 + 24) % 24;
        bool offPeak = OffPeakStartHourLocal <= OffPeakEndHourLocal
            ? h >= OffPeakStartHourLocal && h < OffPeakEndHourLocal
            : h >= OffPeakStartHourLocal || h < OffPeakEndHourLocal;
        return offPeak ? off : ImportTariffUsdPerKwh;
    }
}

public sealed record CompressionParameters
{
    public double InletBar { get; init; } = 30.0;
    public double OutletBar { get; init; } = 350.0;
    public int Stages { get; init; } = 3;
}

/// <summary>
/// Optional firm delivery requirement and hydrogen buffer tank. When <see cref="FirmDemandKgPerHour"/> is null the
/// plant simply produces whatever the renewable resource allows (the default). When set, the offtaker needs that
/// constant flow: the tank fills when the electrolyzer out-produces demand and empties when it does not, production is
/// turned down in proportion when the tank is full, and LCOH is quoted per kilogram actually DELIVERED.
/// Each project year starts with the tank at <see cref="InitialInventoryFraction"/> (weather repeats yearly).
/// </summary>
public sealed record SupplyParameters
{
    public double? FirmDemandKgPerHour { get; init; } = null;
    public double StorageCapacityKg { get; init; } = 0.0;

    /// <summary>PLACEHOLDER installed cost of compressed storage, USD per kg of capacity. Replace with a quote.</summary>
    public double StorageCapexUsdPerKg { get; init; } = 600.0;

    public double InitialInventoryFraction { get; init; } = 0.0;
}

public sealed record ScenarioConfig
{
    public string Name { get; init; } = "Scenario";
    public OperatingMode Mode { get; init; } = OperatingMode.OffGrid;
    public MatchingPolicy Matching { get; init; } = MatchingPolicy.Hourly;
    public ElectrolyzerParameters Electrolyzer { get; init; } = new();
    public PvParameters Pv { get; init; } = new();
    public WindParameters Wind { get; init; } = new();
    public CompressionParameters Compression { get; init; } = new();
    public GridParameters Grid { get; init; } = new();
    public FinancialParameters Finance { get; init; } = new();
    public SupplyParameters Supply { get; init; } = new();
}
