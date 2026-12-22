namespace WorldSim.Core;

// Opening doctrine and industrial specialisation. Values are game indices, not measured specifications.
// Keep the original stock grade stable: aircraft losses are keyed by this grade across saves.
public readonly record struct EquipmentTechnology(int Armour, int Guns, int Air, int Surface, int Undersea,
    int Deck, double LandIndustry, double AirIndustry, double NavalIndustry)
{
    public static EquipmentTechnology Opening(string id, int baseline)
    {
        var general = Math.Clamp(baseline, 20, 72);
        return id switch
        {
            "USA" => new(86, 82, 90, 88, 92, 92, .95, .98, .97),
            "PRK" => new(32, 44, 26, 24, 28, 12, .62, .12, .48),
            "RUS" => new(68, 74, 69, 63, 76, 57, .92, .91, .88),
            "CHN" => new(49, 56, 46, 48, 43, 26, .83, .55, .74),
            "GBR" => new(81, 76, 82, 83, 87, 72, .79, .84, .93),
            "FRA" => new(80, 78, 82, 80, 83, 78, .87, .92, .91),
            "DEU" => new(87, 85, 75, 79, 84, 40, .96, .65, .93),
            "JPN" => new(79, 76, 78, 86, 84, 50, .79, .62, .96),
            "ITA" => new(70, 76, 74, 80, 69, 67, .78, .68, .87),
            "ESP" => new(66, 63, 73, 74, 65, 66, .55, .5, .76),
            "IND" => new(54, 57, 57, 58, 55, 51, .49, .37, .52),
            "PAK" => new(49, 51, 52, 48, 56, 18, .41, .3, .32),
            "ISR" => new(84, 80, 86, 69, 74, 30, .88, .53, .42),
            "IRN" => new(43, 47, 42, 43, 50, 16, .43, .22, .39),
            "KOR" => new(71, 76, 69, 69, 67, 39, .73, .37, .76),
            "TWN" => new(57, 62, 72, 66, 49, 32, .42, .46, .38),
            "AUS" or "CAN" => new(65, 68, 76, 74, 69, 45, .34, .41, .54),
            "SWE" => new(77, 80, 80, 75, 82, 40, .82, .84, .84),
            "NLD" or "NOR" => new(74, 73, 76, 80, 76, 44, .35, .29, .75),
            "BRA" => new(44, 50, 50, 54, 56, 40, .54, .59, .46),
            "TUR" or "GRC" => new(55, 57, 65, 62, 61, 31, .38, .32, .44),
            "SAU" or "ARE" or "QAT" or "KWT" => new(69, 63, 74, 53, 28, 23, .12, .08, .1),
            "UKR" or "BLR" => new(61, 65, 54, 39, 29, 21, .71, .45, .33),
            "POL" or "CZE" or "SVK" => new(55, 62, 51, 44, 42, 18, .67, .44, .25),
            _ => new(general, general + 2, general - 3, general - 6, general - 10, general - 14,
                general / 180d, general / 310d, general / 260d)
        };
    }

    public int Grade(EquipmentCategory category) => category switch
    {
        EquipmentCategory.Aircraft => Air,
        EquipmentCategory.SurfaceShips => Surface,
        EquipmentCategory.Submarines => Undersea,
        EquipmentCategory.AircraftCarriers => Deck,
        EquipmentCategory.Artillery => Guns,
        EquipmentCategory.ArmoredVehicles => Armour - 3,
        _ => Armour
    };

    public double Domestic(EquipmentCategory category) => category switch
    {
        EquipmentCategory.Aircraft => AirIndustry,
        EquipmentCategory.Submarines or EquipmentCategory.AircraftCarriers or EquipmentCategory.SurfaceShips => NavalIndustry,
        _ => LandIndustry
    };
}

public sealed record Modernisation(DateOnly Month, double Land, double Air, double Navy);
public sealed record MaritimePressure(DateOnly On, double Mines, double Interdiction)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public System.Collections.Immutable.ImmutableArray<PortHazard>? Ports { get; init; }
}
