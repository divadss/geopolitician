namespace WorldSim.Core;

public sealed record LeadershipProfile(OpeningOffice Opening, IReadOnlyList<string> FictionalNames, bool SeparateOffice = false,
    bool ChangesWithCabinet = false, IReadOnlyList<LeadershipAppointment>? Appointments = null)
{
    // Scoped to the polity that owns the mandate. Existing identities in
    // saves remain valid. No succession depends on a supply of personal names.
    public static string OfficeKey(DateOnly accession, string office, string? predecessor = null)
    {
        var key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"office/{accession.DayNumber}/{office}");
        return key == predecessor ? key + "/next" : key;
    }

    public string NameFor(DateOnly accession, string office, string? predecessor = null)
    {
        // Simulation identity only, never rendered as an office label.
        if (FictionalNames.Count == 0) return OfficeKey(accession, office, predecessor);
        var seed = unchecked((uint)accession.DayNumber * 16777619u);
        foreach (var character in office) seed = unchecked(seed * 16777619u ^ character);
        var index = (int)(seed % (uint)FictionalNames.Count);
        return FictionalNames[index] == predecessor ? FictionalNames[(index + 1) % FictionalNames.Count] : FictionalNames[index];
    }
}

public sealed record LeadershipAppointment(DateOnly Date, string Authority, string Affiliation, string Source);
