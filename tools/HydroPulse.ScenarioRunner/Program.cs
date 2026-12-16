using System.Text.Json;
using System.Text.Json.Serialization;
using HydroPulse.Domain.Engineering;

// Usage: dotnet run --project tools\HydroPulse.ScenarioRunner -c Release [repoRoot]
// Reads data/weather/{nairobi,turkana}-2024.csv and writes out/results.json and out/dashboard.html,
// and copies the dashboard into the API's wwwroot so the API serves it (with the live view) at /.

string root = args.Length > 0 ? Path.GetFullPath(args[0]) : Directory.GetCurrentDirectory();
string weatherDir = Path.Combine(root, "data", "weather");
string outDir = Path.Combine(root, "out");
Directory.CreateDirectory(outDir);

WeatherSeries Load(string name, string file)
{
    string path = Path.Combine(weatherDir, file);
    if (!File.Exists(path))
        throw new FileNotFoundException($"Weather file not found: {path}. Run from the repo root or pass it as the first argument.");
    var series = NasaPowerCsvParser.Parse(name, File.ReadLines(path));
    Console.WriteLine($"Loaded {name}: {series.Samples.Count} hours, elevation {series.ElevationM:F0} m, {series.FilledMissingValues} missing values filled");
    return series;
}

var nairobi = Load("Nairobi", "nairobi-2024.csv");
var turkanaNasa = Load("Lake Turkana", "turkana-2024.csv");

// The raw NASA POWER wind for Lake Turkana is far too low (mean 6.6 m/s at 50 m, against an 11 m/s average reported by the
// Lake Turkana Wind Power environmental assessment). The built-in Turkana sites therefore scale the NASA wind to a mean
// of 10.0 m/s at 50 m, keeping NASA's hourly pattern. The height of the published average is not stated, so 10.0 is the
// conservative end of the plausible 10.0 to 10.7 range. Replace with measured data via data/sites.json.
const double TurkanaTargetMean50mMs = 10.0;
double turkanaScale = TurkanaTargetMean50mMs / turkanaNasa.Samples.Average(x => x.WindSpeed50mMs);
var turkana = turkanaNasa.WithWindScaled(turkanaScale);
Console.WriteLine($"  Lake Turkana: wind speeds scaled x{turkanaScale:F2} to a {TurkanaTargetMean50mMs:F1} m/s mean at 50 m (published average, see docs/SOURCES.md)");

// Demo plant: 10 MW electrolyzer. Renewable capacity is sized by the sweep below.
var electrolyzer = new ElectrolyzerParameters { RatedPowerKw = 10_000 };

var siteList = new List<(string Label, WeatherSeries Weather, PvParameters Pv, WindParameters Wind)>
{
    ("Nairobi solar",       nairobi, new PvParameters { CapacityKwp = 10_000 }, new WindParameters()),
    ("Lake Turkana wind",   turkana, new PvParameters(), new WindParameters { CapacityKw = 10_000 }),
    ("Lake Turkana hybrid", turkana, new PvParameters { CapacityKwp = 5_000 }, new WindParameters { CapacityKw = 5_000 }),
};

// Optional buyer sites from data/sites.json (measured or NASA weather).
var siteFile = SiteFile.Load(root);
var customNotes = new List<string>();
var measuredLabels = new HashSet<string>();
var customDataNotes = new Dictionary<string, string>();
var windScales = new Dictionary<string, double>
{
    ["Lake Turkana wind"] = turkanaScale,
    ["Lake Turkana hybrid"] = turkanaScale
};
customDataNotes["Lake Turkana wind"] = customDataNotes["Lake Turkana hybrid"] =
    $"Scaled to {TurkanaTargetMean50mMs:F1} m/s at 50 m, the conservative end of the 11 m/s average in the Lake Turkana Wind Power environmental assessment summary (the height of that average is not stated, so the conversion to 50 m is ours).";
if (siteFile is not null)
{
    if (!siteFile.IncludeBuiltIn) siteList.Clear();
    foreach (var entry in siteFile.Sites)
    {
        var w = SiteFile.LoadWeather(weatherDir, entry);
        if (entry.TargetMeanWind50mMs is > 0)
        {
            double mean = w.Samples.Average(x => x.WindSpeed50mMs);
            double factor = entry.TargetMeanWind50mMs.Value / mean;
            w = w.WithWindScaled(factor);
            windScales[entry.Label] = factor;
            Console.WriteLine($"  {entry.Label}: wind speeds scaled x{factor:F2} (mean 50 m {mean:F2} -> {entry.TargetMeanWind50mMs.Value:F2} m/s)");
        }
        Console.WriteLine($"Loaded {entry.Label} ({entry.Format}): {w.Samples.Count} hours, {w.FilledMissingValues} missing values filled");
        siteList.Add((entry.Label, w, new PvParameters { CapacityKwp = entry.PvKwp }, new WindParameters { CapacityKw = entry.WindKw }));
        if (entry.Format.Equals("measured", StringComparison.OrdinalIgnoreCase)) measuredLabels.Add(entry.Label);
        if (!string.IsNullOrWhiteSpace(entry.DataNote)) customDataNotes[entry.Label] = entry.DataNote!;
        customNotes.Add($"{entry.Label}: {(entry.Format.Equals("measured", StringComparison.OrdinalIgnoreCase) ? "customer measured data" : "NASA POWER")}"
            + (string.IsNullOrWhiteSpace(entry.DataNote) ? "" : $" ({entry.DataNote})"));
    }
}
var sites = siteList.ToArray();

// Per-site weather data quality, shown on the dashboard next to any scenario that uses wind.
const string TurkanaWindNote =
    "The Lake Turkana Wind Power environmental assessment reports an average wind speed of 11 m/s measured at 43 to 83 m, " +
    "and published expected output of 1,250 to 1,440 GWh a year for about 300 MW (roughly 46 to 55% capacity factor by our arithmetic). " +
    "This data gives far less, so the wind speeds here are too low.";
var siteData = sites.ToDictionary(
    st => st.Label,
    st => new
    {
        kind = measuredLabels.Contains(st.Label) ? "measured" : windScales.ContainsKey(st.Label) ? "scaled" : "reanalysis",
        windScale = windScales.TryGetValue(st.Label, out var ws) ? Math.Round(ws, 3) : (double?)null,
        meanWind50mMs = Math.Round(st.Weather.Samples.Average(x => x.WindSpeed50mMs), 2),
        note = customDataNotes.TryGetValue(st.Label, out var dn) ? dn
             : (!measuredLabels.Contains(st.Label) && !windScales.ContainsKey(st.Label) && st.Label.Contains("Turkana", StringComparison.OrdinalIgnoreCase) ? TurkanaWindNote : null)
    });

var modes = new (string Key, string Label, OperatingMode Mode, MatchingPolicy Matching)[]
{
    ("offgrid", "Off-grid (onsite)",                OperatingMode.OffGrid,       MatchingPolicy.Hourly),
    ("none",    "Grid-connected, no matching",      OperatingMode.GridConnected, MatchingPolicy.None),
    ("monthly", "Grid-connected, monthly matching", OperatingMode.GridConnected, MatchingPolicy.Monthly),
    ("hourly",  "Grid-connected, hourly matching",  OperatingMode.GridConnected, MatchingPolicy.Hourly),
};

// Renewable capacity as a multiple of electrolyzer rating: 0.5-4.0 in steps of 0.25, then 4.5-8.0 in steps of 0.5.
var ratios = Enumerable.Range(2, 15).Select(i => i * 0.25)
    .Concat(Enumerable.Range(9, 8).Select(i => i * 0.5))
    .ToArray();
var scenarios = new List<object>();

// Solar/wind split search for hybrid sites: PV share 0-100% in 10% steps, using the same capacity ratios as the sizing sweep
// so that the best split can never look worse than a pure-wind or pure-solar sweep.
var pvShares = Enumerable.Range(0, 11).Select(i => i / 10.0).ToArray();

// Firm-supply study: a constant offtake (a fraction of the electrolyzer's rated hydrogen output) that must be delivered
// with at least the target reliability. Tank sizes are in hours of that offtake; renewable sizes 0.5x to 8x in 0.5 steps.
// The offtake is tried at several fractions of the electrolyzer's rated output. Costs scale linearly with plant size, so a
// higher fraction is the same as a smaller electrolyzer for that offtake; the cheapest fraction is the right-sized plant.
var firmDemandFractions = new[] { 0.30, 0.50, 0.70, 0.85, 1.00 };
const double FirmReliabilityTarget = 0.95;
var storageHours = new[] { 0.0, 6.0, 12.0, 24.0, 48.0, 72.0, 120.0, 168.0 };
var firmRatios = Enumerable.Range(1, 16).Select(i => i * 0.5).ToArray();
double firmCompressionKwhPerKg = CompressionModel.EnergyKwhPerKg(
    new CompressionParameters().InletBar, new CompressionParameters().OutletBar, new CompressionParameters().Stages);
double ratedKgPerHour = PlantDispatch.Run(new ElectrolyzerModel(electrolyzer), 1e9, 0.0, firmCompressionKwhPerKg).H2KgPerHour;

Console.WriteLine();
Console.WriteLine($"{"Scenario",-58} {"Ratio",5} {"LCOH $/kg",10} {"El. CF",7} {"RE CF",6} {"H2 t/yr",8} {"Sim.RE",7} {"Mon.RE",7} {"CO2 kg/kg",9}");

foreach (var site in sites)
{
    foreach (var mode in modes)
    {
        string label = $"{site.Label} | {mode.Label}";
        var baseCfg = new ScenarioConfig
        {
            Name = label,
            Mode = mode.Mode,
            Matching = mode.Matching,
            Electrolyzer = electrolyzer,
            Pv = site.Pv,
            Wind = site.Wind
        };

        // Sites with both solar and wind: find the best solar/wind split first, then size around it.
        IReadOnlyList<MixPoint>? mix = null;
        double? bestPvShare = null;
        if (site.Pv.CapacityKwp > 0 && site.Wind.CapacityKw > 0)
        {
            double totalKw = site.Pv.CapacityKwp + site.Wind.CapacityKw;
            mix = ScenarioAnalysis.OptimizeMix(baseCfg, site.Weather, pvShares, ratios);
            bestPvShare = ScenarioAnalysis.BestPvShare(mix) ?? 0.5;
            baseCfg = baseCfg with
            {
                Pv = baseCfg.Pv with { CapacityKwp = bestPvShare.Value * totalKw },
                Wind = baseCfg.Wind with { CapacityKw = (1.0 - bestPvShare.Value) * totalKw }
            };
        }

        var sweep = ScenarioAnalysis.SweepRatio(baseCfg, site.Weather, ratios);
        double best = ScenarioAnalysis.BestRatio(sweep) ?? 1.5;

        var cfg = ScenarioAnalysis.ScaleRenewables(baseCfg, best);
        var result = ScenarioRunner.Run(cfg, site.Weather);
        var sensitivity = ScenarioAnalysis.Sensitivity(cfg, site.Weather);

        var candidates = firmDemandFractions.Select(f =>
        {
            double demand = f * ratedKgPerHour;
            var pts = ScenarioAnalysis.SweepStorage(baseCfg, site.Weather, demand, storageHours, firmRatios, FirmReliabilityTarget);
            return (Fraction: f, Demand: demand, Points: pts, Best: ScenarioAnalysis.BestStorage(pts));
        }).ToList();
        var chosen = candidates.Where(c => c.Best != null).OrderBy(c => c.Best!.LcohUsdPerKg!.Value).FirstOrDefault();
        if (chosen.Points == null) chosen = candidates[0];
        var storage = chosen.Points;
        var bestStorage = chosen.Best;
        var firm = new
        {
            demandKgPerHour = chosen.Demand,
            demandFractionOfRated = chosen.Fraction,
            reliabilityTarget = FirmReliabilityTarget,
            storageCapexUsdPerKg = new SupplyParameters().StorageCapexUsdPerKg,
            points = storage,
            best = bestStorage,
            fractions = candidates.Select(c => new { fraction = c.Fraction, bestLcohUsdPerKg = c.Best?.LcohUsdPerKg, tankHours = c.Best?.StorageHours, ratio = c.Best?.BestRatio })
        };

        scenarios.Add(new
        {
            id = $"{site.Label}|{mode.Key}",
            site = site.Label,
            modeKey = mode.Key,
            mode = mode.Label,
            bestRatio = best,
            bestPvShare,
            mix,
            result,
            sweep,
            sensitivity,
            firm
        });

        var y = result.Year1;
        string edge = best >= ratios[^1] ? " <- at sweep limit" : "";
        Console.WriteLine(
            $"{label,-58} {best,5:F2} {(result.Finance.LcohUsdPerKg?.ToString("F2") ?? "n/a"),10} " +
            $"{y.ElectrolyzerCapacityFactor,7:P0} {y.RenewableCapacityFactor,6:P0} {y.HydrogenTonnes,8:F0} " +
            $"{y.SimultaneousRenewableShare,7:P0} {y.MonthlyMatchedShare,7:P0} {result.Carbon!.PhysicalKgCo2PerKgH2,9:F2}{edge}" +
            (bestPvShare is { } share ? $"  [PV {share:P0} / wind {1 - share:P0}]" : ""));
        Console.WriteLine(bestStorage is { } bs
            ? $"{"",-58}   firm at {FirmReliabilityTarget:P0}, electrolyzer sized {1 / chosen.Fraction:F2}x demand: tank {bs.StorageHours:F0} h, size {bs.BestRatio:F1}x, ${bs.LcohUsdPerKg:F2}/kg"
            : $"{"",-58}   firm at {FirmReliabilityTarget:P0}: target not met by any tank up to {storageHours[^1]:F0} h");
    }
}

var fx = await FxRates.LoadAsync(Path.Combine(root, "data", "fx-cache.json"));

var output = new
{
    generatedUtc = DateTime.UtcNow,
    weatherSource = "NASA POWER hourly (CERES SYN1deg irradiance, MERRA-2 wind/temperature), year 2024, UTC"
        + (customNotes.Count > 0 ? ". Buyer sites: " + string.Join("; ", customNotes) : ""),
    note = "All technical and financial defaults are placeholders; replace with cited or customer values.",
    assumptions = new ScenarioConfig { Electrolyzer = electrolyzer },
    fx,
    siteData,
    scenarios
};

var options = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    Converters = { new JsonStringEnumConverter() }
};

string json = JsonSerializer.Serialize(output, options);
string jsonPath = Path.Combine(outDir, "results.json");
File.WriteAllText(jsonPath, json);
Console.WriteLine();
Console.WriteLine($"Wrote {jsonPath} ({json.Length / 1024} KB)");

// Embed the results into the standalone dashboard page.
string templatePath = Path.Combine(AppContext.BaseDirectory, "dashboard.template.html");
if (File.Exists(templatePath))
{
    string html = File.ReadAllText(templatePath).Replace("__RESULTS_JSON__", json.Replace("</", "<\\/"));
    string htmlPath = Path.Combine(outDir, "dashboard.html");
    File.WriteAllText(htmlPath, html);
    Console.WriteLine($"Wrote {htmlPath}  <- open this in a browser");
    await LiveAssets.PublishAsync(root, html);
}
else
{
    Console.WriteLine("dashboard.template.html not found next to the runner; skipped dashboard.html.");
}
