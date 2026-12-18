using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Data;

internal sealed record OpeningCalibration(
    DateOnly Opening,
    IReadOnlyDictionary<string, CountryCalibration> Countries,
    IReadOnlyDictionary<string, RegionCalibration> Regions,
    IReadOnlyList<MigrationCalibration> Migration,
    IReadOnlyList<IndustrialTradeCalibration>? IndustrialTrade = null, IReadOnlyList<HazardLocation>? Volcanoes = null,
    IReadOnlyList<HazardLocation>? Epicentres = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string, double> UrbanShares { get; init; } = new Dictionary<string, double>();

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string, OpeningTariffs> Tariffs { get; init; } = new Dictionary<string, OpeningTariffs>();

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string, EnergyOrigin> EnergyOrigins { get; init; } = new Dictionary<string, EnergyOrigin>();

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string, FoodSupplyCalibration> FoodSupply { get; init; } = new Dictionary<string, FoodSupplyCalibration>();

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string, VisitorAccommodation> Accommodation { get; init; } = new Dictionary<string, VisitorAccommodation>();

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string, double> PeakGroundAcceleration { get; init; } = new Dictionary<string, double>();

    [System.Text.Json.Serialization.JsonIgnore]
    public MigrantStock[] Migrants { get; init; } = [];

    public static OpeningCalibration Load(string? file, string scenarioPath, DateOnly start)
    {
        if (file is null) return new(start, new Dictionary<string, CountryCalibration>(), new Dictionary<string, RegionCalibration>(), []);
        if (file != Path.GetFileName(file) || !file.EndsWith(".json", StringComparison.Ordinal))
            throw new InvalidDataException("Invalid opening calibration filename.");
        var catalog = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(scenarioPath))!, "..", "catalogs", file);
        using var stream = File.OpenRead(catalog);
        var result = JsonSerializer.Deserialize<OpeningCalibration>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException("Missing opening calibration.");
        if (result.Opening != start) throw new InvalidDataException("The opening calibration must match the scenario start date.");
        if (result.Countries is null) throw new InvalidDataException("Missing country calibration.");
        if (file == "opening-calibration-2000.json")
            result = EconomicObservation.Apply(result, Path.GetDirectoryName(catalog)!);
        if (result.Regions is null || result.Migration is null ||
            result.Countries.Values.Any(country =>
                !OptionalRange(country.Productivity, 0.01, 20) ||
                !OptionalRange(country.MonthlyHours, 1, 744) ||
                !OptionalRange(country.ResearchOutputShare, 0, 1) ||
                !OptionalRange(country.Inflation, -0.5, 1) ||
                !OptionalRange(country.ConsumptionShare, 0.01, 2) ||
                !OptionalRange(country.InvestmentShare, 0.01, 2) ||
                !OptionalRange(country.GrossSavingShare, 0, 1) ||
                !OptionalRange(country.PreOpeningGrowth, -0.75, 2) ||
                !OptionalRange(country.OpeningGrowth, -0.75, 2) ||
                !OptionalRange(country.PrivateCreditShare, 0.001, 4) ||
                !OptionalRange(country.CerealTonnes, 0, 1_000_000_000) ||
                !OptionalRange(country.DefenseSpendingShare, 0, 1) ||
                !OptionalRange(country.BankCapitalShare, 0.001, 0.31) ||
                !OptionalRange(country.NonperformingShare, 0, 1) ||
                !OptionalRange(country.AverageHospitalStay, 0.1, 365) ||
                country.CurativeBeds is <= 0 || country.AnnualDischarges is <= 0 ||
                country.PrimarySchool is { } primary && (primary.Year < start.Year - 1 || primary.Year > start.Year ||
                    primary.Duration is < 1 or > 12 || primary.Teachers is <= 0 || primary.Enrolled is <= 0 ||
                    (primary.Enrolled is null) != (primary.GrossPercent is null) ||
                    primary.Teachers is null && primary.Enrolled is null ||
                    !OptionalRange(primary.GrossPercent, 0.1, 500) || primary.AnnualCohort > int.MaxValue) ||
                country.PupilsPerTeacher is < 1 or > 100 || country.SchoolAdmissionMonth is < 1 or > 12 ||
                country.Defense is { } defense && (!Uri.TryCreate(defense.Source, UriKind.Absolute, out var source) ||
                    source.Scheme != Uri.UriSchemeHttps || defense.NoStandingForce && defense.ReserveCallups != null ||
                    defense.ReserveCallups is <= 0 or > 10000) ||
                !ValidProfile(country.TourismNights) || !ValidProfile(country.ElectricityUse) || !ValidHistory(country.Historical) ||
                country.Food is { } food && (!Positive(food.AnnualDemand) || !Positive(food.AnnualHarvest) ||
                    !Positive(food.OpeningStock) || food.HarvestMonth is < 1 or > 12)) ||
            result.IndustrialTrade is { } trade && (trade.Any(link => link.FromCountryId == link.ToCountryId ||
                !Positive(link.MonthlyValueUsdMillions)) ||
                trade.Count != trade.DistinctBy(link => (link.FromCountryId, link.ToCountryId)).Count()) ||
            result.Epicentres?.Any(point => point.Latitude is < -90 or > 90 || point.Longitude is < -180 or > 180) == true ||
            result.Volcanoes?.Any(point => point.Latitude is < -90 or > 90 || point.Longitude is < -180 or > 180) == true ||
            result.Regions.Values.Any(region => !OptionalRange(region.Unemployment, 0, 0.99) || region.IncomePerResident is <= 0) ||
            result.Migration.Any(route => string.IsNullOrWhiteSpace(route.FromRegionId) ||
                string.IsNullOrWhiteSpace(route.ToRegionId) || route.FromRegionId == route.ToRegionId || route.AnnualRegisteredMoves <= 0) ||
            result.Migration.Select(item => (item.FromRegionId, item.ToRegionId)).Distinct().Count() != result.Migration.Count)
            throw new InvalidDataException("Invalid opening calibration values.");
        var tariffs = Path.Combine(Path.GetDirectoryName(catalog)!, "tariffs-2000.json");
        if (file == "opening-calibration-2000.json" && File.Exists(tariffs))
        {
            var observations = JsonSerializer.Deserialize<Dictionary<string, OpeningTariffs>>(File.ReadAllText(tariffs), ScenarioLoader.JsonOptions);
            bool Valid(TariffAnchor? a) => a is null || a.Rate is >= 0 and <= 1 && a.Year >= 1995 && a.Year <= start.Year;
            if (observations is null || observations.Values.Any(t => t is null || !Valid(t.Manufactures) || !Valid(t.Primary)))
                throw new InvalidDataException("Invalid tariff calibration.");
            result = result with { Tariffs = observations };
        }
        var energy = Path.Combine(Path.GetDirectoryName(catalog)!, "energy-2000.json");
        if (file == "opening-calibration-2000.json" && File.Exists(energy))
        {
            var origins = JsonSerializer.Deserialize<Dictionary<string, EnergyOrigin>>(File.ReadAllText(energy), ScenarioLoader.JsonOptions);
            if (origins is null || origins.Values.Any(x => x is null || !Positive(x.Demand) || x.Generation is not { Length: 8 } ||
                x.Use is not { Length: 3 } || x.Extraction is not { Length: 3 } ||
                  !OptionalRange(x.OilReserves, 0, double.MaxValue) || !OptionalRange(x.GasReserves, 0, double.MaxValue) ||
                x.Generation.Concat(x.Use).Concat(x.Extraction).Any(v => v < 0 || !double.IsFinite(v))))
                throw new InvalidDataException("Invalid energy calibration.");
            result = result with { EnergyOrigins = origins };
        }
        var foodSupply = Path.Combine(Path.GetDirectoryName(catalog)!, "food-supply-2000.json");
        if (file == "opening-calibration-2000.json" && File.Exists(foodSupply))
        {
            var supply = JsonSerializer.Deserialize<Dictionary<string, FoodSupplyCalibration>>(File.ReadAllText(foodSupply), ScenarioLoader.JsonOptions);
            if (supply is null || supply.Any(row => row.Key.Length != 3 || row.Value is not { } item ||
                item.AnnualDemand is null && item.CerealTonnes is null ||
                item.AnnualDemand is { } demand && !Positive(demand) ||
                item.SelfSufficiency is { } share && (item.AnnualDemand is null || !Positive(share)) ||
                item.Imports is { } imports && (item.SelfSufficiency is not { } domestic || !Positive(imports.Share) ||
                    Math.Abs(domestic + imports.Share - 1) > 1e-8 || imports.Suppliers is not { Length: > 0 } ||
                    imports.Suppliers.Any(s => s is null || s == row.Key || !supply.ContainsKey(s)) ||
                    imports.Suppliers.Distinct().Count() != imports.Suppliers.Length) ||
                item.Relief is { } relief && (relief.People <= 0 ||
                    relief.MonthlyUnits is { } monthly && !Positive(monthly)) ||
                item.AnnualShipments is { } shipments && shipments.Any(route => route.Key == row.Key ||
                    !supply.ContainsKey(route.Key) || !Positive(route.Value)) ||
                item.RegionalHarvest is { } groups && (groups.Length == 0 || groups.Any(group =>
                    group is null || !Positive(group.Weight) || group.Regions is not { Length: > 0 } ||
                    group.Regions.Any(string.IsNullOrEmpty))) ||
                item.Grant is { } grant && (grant.Recipient is null || grant.Recipient == row.Key ||
                    !result.Countries.ContainsKey(grant.Recipient) || !Positive(grant.MonthlyUnits) ||
                    grant.FirstMonth < start || grant.FirstMonth.Day != 1 || grant.FinalMonth.Day != 1 ||
                    grant.FinalMonth < grant.FirstMonth) ||
                !OptionalRange(item.CerealTonnes, 0, 1_000_000_000)))
                throw new InvalidDataException("Invalid aggregate food supply calibration.");
            result = result with { FoodSupply = supply };
        }
        var shaking = Path.Combine(Path.GetDirectoryName(catalog)!, "seismic-hazard-1999.json");
        if (file == "opening-calibration-2000.json" && File.Exists(shaking))
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(shaking), ScenarioLoader.JsonOptions);
            if (data is not { Count: > 0 } || data.Values.Any(pga => !double.IsFinite(pga) || pga is < 0 or > 9.78))
                throw new InvalidDataException("Invalid 1999 GSHAP peak ground acceleration.");
            result = result with { PeakGroundAcceleration = data };
        }
        var stays = Path.Combine(Path.GetDirectoryName(catalog)!, "visitor-accommodation-2000.json");
        if (file == "opening-calibration-2000.json" && File.Exists(stays))
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, VisitorAccommodation>>(File.ReadAllText(stays), ScenarioLoader.JsonOptions);
            if (data is not { Count: > 0 } || data.Values.Any(s => s is null || s.Beds <= 0 ||
                s.ForeignNights is < 1 or > 365 || s.DomesticNights is < 1 or > 365))
                throw new InvalidDataException("Invalid visitor accommodation capacity or stay length.");
            result = result with { Accommodation = data };
        }
        var migrants = Path.Combine(Path.GetDirectoryName(catalog)!, "migrant-stock-2000.json");
        if (file == "opening-calibration-2000.json" && File.Exists(migrants))
        {
            var stocks = JsonSerializer.Deserialize<MigrantStock[]>(File.ReadAllText(migrants), ScenarioLoader.JsonOptions);
            if (stocks is null || stocks.Any(s => s is null || string.IsNullOrEmpty(s.Home) || string.IsNullOrEmpty(s.Host) ||
                s.Home == s.Host || s.Residents is <= 0 or > 1_000_000_000) ||
                stocks.DistinctBy(s => (s.Home, s.Host)).Count() != stocks.Length)
                throw new InvalidDataException("Invalid migrant stock calibration.");
            result = result with { Migrants = stocks };
        }
        var urban = Path.Combine(Path.GetDirectoryName(catalog)!, "urban-2000.json");
        if (file != "opening-calibration-2000.json" || !File.Exists(urban)) return result;
        var shares = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(urban), ScenarioLoader.JsonOptions);
        if (shares is null || shares.Values.Any(x => !OptionalRange(x, 0, 1)))
            throw new InvalidDataException("Invalid opening urban shares.");
        return result with { UrbanShares = shares };
    }

    private static bool Positive(double value) => double.IsFinite(value) && value > 0;
    private static bool OptionalRange(double? value, double minimum, double maximum) =>
        value is null || value >= minimum && value <= maximum;

    private static bool ValidProfile(IReadOnlyList<double>? values) =>
        values is null || values.Count == 12 && values.All(Positive) && double.IsFinite(values.Sum());

    private static bool ValidHistory(IReadOnlyList<HistoricalYearCalibration>? history) => history is null ||
        history.All(year => year.Year is >= 2000 and <= 2005 && OptionalRange(year.BirthRate, 0, 0.1) &&
            OptionalRange(year.DeathRate, 0, 0.1) && OptionalRange(year.Inflation, -0.5, 1)) &&
        history.SequenceEqual(history.OrderBy(year => year.Year).DistinctBy(year => year.Year));
}

internal sealed record CountryCalibration(double? Productivity = null, double? MonthlyHours = null,
    double? ResearchOutputShare = null, double? Inflation = null, double? BankCapitalShare = null,
    int? CurativeBeds = null, double? AverageHospitalStay = null, int? PupilsPerTeacher = null,
    int? SchoolAdmissionMonth = null, FoodCalibration? Food = null,
    IReadOnlyList<double>? TourismNights = null, IReadOnlyList<double>? ElectricityUse = null,
    double? ConsumptionShare = null, double? InvestmentShare = null, double? PrivateCreditShare = null,
    double? CerealTonnes = null, double? DefenseSpendingShare = null, double? PreOpeningGrowth = null, double? OpeningGrowth = null, double? GrossSavingShare = null,
    IReadOnlyList<HistoricalYearCalibration>? Historical = null, OpeningDefenseCalibration? Defense = null,
    DefenseExpenditure? DefenseCosts = null, double? NonperformingShare = null,
    PrimarySchoolCalibration? PrimarySchool = null, int? AnnualDischarges = null,
    IReadOnlyList<string>? TourismExcludedRegions = null, IReadOnlyList<double>? IncomeShares = null,
    bool SupplementalDemand = false, bool EstimatedProductivity = false, bool EstimatedCredit = false,
    bool EstimatedImpairment = false, string? CapitalMethod = null);

internal sealed record PrimarySchoolCalibration(int Year, int Duration, int? Teachers, int? Enrolled, double? GrossPercent)
{
    // Gross enrolment divides all pupils, including repeaters, by the official school-age population.
    public double? AnnualCohort => Enrolled * 100d / GrossPercent / Duration;
    public double? IntakeTeachers => Teachers / (double)Duration;
}

internal sealed record RegionCalibration(double? Unemployment = null, int? IncomePerResident = null);
internal sealed record VisitorAccommodation(int Beds, int? ForeignNights = null, int? DomesticNights = null);
internal sealed record FoodCalibration(double AnnualDemand, double AnnualHarvest, double OpeningStock, int HarvestMonth);
internal sealed record FoodSupplyCalibration(double? AnnualDemand = null, double? SelfSufficiency = null, double? CerealTonnes = null,
    FoodImportsCalibration? Imports = null, FoodGrantCalibration? Grant = null,
    RegionalHarvestCalibration[]? RegionalHarvest = null, Dictionary<string, double>? AnnualShipments = null,
    FoodReliefCalibration? Relief = null);
internal sealed record RegionalHarvestCalibration(string[] Regions, double Weight);
internal sealed record FoodReliefCalibration(int People, double? MonthlyUnits = null);
internal sealed record FoodGrantCalibration(string Recipient, DateOnly FirstMonth, DateOnly FinalMonth, double MonthlyUnits);
internal sealed record FoodImportsCalibration(double Share, string[] Suppliers, bool SeaTradeOnly = false,
    bool EstimatedSuppliers = false);
internal sealed record MigrationCalibration(string FromRegionId, string ToRegionId, int AnnualRegisteredMoves);

internal sealed record IndustrialTradeCalibration(string FromCountryId, string ToCountryId, double MonthlyValueUsdMillions);
internal sealed record HazardLocation(double Latitude, double Longitude);

internal sealed record OpeningDefenseCalibration(string Source, bool NoStandingForce = false, int? ReserveCallups = null);
