namespace HydroPulse.Domain.Engineering;

/// <summary>
/// EU greenhouse-gas threshold for renewable and low-carbon hydrogen: 70% savings against a 94 gCO2e/MJ fossil comparator
/// gives 28.2 gCO2e/MJ, which at a lower heating value of 120 MJ/kg is 3.384 kgCO2e/kgH2.
/// The comparator and the 70% saving are from the EU delegated acts (see docs/SOURCES.md); the conversion is arithmetic.
/// </summary>
public static class CarbonThresholds
{
    public const double FossilComparatorGco2PerMj = 94.0;
    public const double MinSavings = 0.70;
    public const double HydrogenLhvMjPerKg = 120.0;
    public const double EuMaxKgCo2PerKgH2 = FossilComparatorGco2PerMj * (1.0 - MinSavings) * HydrogenLhvMjPerKg / 1000.0;
}
