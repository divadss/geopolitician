namespace WorldSim.Core;

public static class InstitutionProfiles
{
    public static InstitutionalProfile Opening(CountryDefinition country)
    {
        if (country.Institutions is { } recorded) return recorded;
        var (competition, checks, liberties) = country.Regime switch
        {
            "Liberal democracy" => (88, 85, 88),
            "Electoral democracy" or "Parliamentary democracy" or "Federal democracy" => (72, 60, 67),
            "Electoral autocracy" => (43, 35, 38),
            "Closed autocracy" => (12, 21, 21),
            _ => (48, 47, 49),
        };
        var publicFinance = Math.Clamp((country.IncomeTaxRate + country.SalesTaxRate) * 1.4 + 0.22, 0.25, 0.85);
        var tax = country.IncomeTaxRate * 100;
        var (form, succession) = country.ParliamentaryProfile?.HeadOfState.Title == "Monarch" ||
            country.Leadership?.Opening.Title is "Monarch" or "King" or "Queen" or "Sultan" or "Emir"
                ? ("Monarchy", "Dynastic succession")
                : country.ExecutiveElectionLaw is not null ? ("Republic", "Direct presidential election")
                : country.ElectionLaw?.FormsGovernment == true
                    ? ("Parliamentary government", "Legislative cabinet appointment")
                    : ("Separate executive", "Appointment or internal succession");
        var competitionLaw = country.ElectionLaw?.SharedSchedule?.TermIsEstimated == false ||
            country.ElectionLaw?.HasObservedFirstPoll == true ? Math.Max(competition, 60) : competition;
        var income = country.Opening?.PurchasingPower ?? OpeningStatistics.Default.PurchasingPower;
        var market = Math.Clamp(62 + Math.Log(Math.Max(1, income) / 100) * 4, 38, 84);
        var social = Math.Clamp(45 + Math.Log(Math.Max(1, income) / 100) * 3, 25, 70);
        var decentralization = country.Regions.Length > 1 ? 46 : 30;
        var freedoms = new EconomicFreedoms(market, market + 2, market - 4, (market + checks) / 2, market - 1);
        var axes = new PoliticalAxes(competition, checks, liberties, social, decentralization, 25, 65, market,
            Math.Min(90, 22 + tax * 1.6), (50 + checks) / 2, market - 2, freedoms);
        var privateIndustry = Math.Clamp(0.55 + (market - 50) / 100, 0.40, 0.83);
        var privateServices = privateIndustry - 0.10;
        var practice = new InstitutionRules(InstitutionRules.State, axes,
            new(new(privateIndustry, 0.90 - privateIndustry, 0.07, 0.03),
                new(privateServices, 0.90 - privateServices, 0.07, 0.03)),
            new(publicFinance, 0.93 - publicFinance, 0.05, 0.02), market);
        return new(form, succession, country.Assembly?.Chamber ?? country.ElectionLaw?.Chamber ?? "Legislative or advisory body",
            country.ExecutiveElectionLaw?.Office ?? country.ParliamentaryProfile?.HeadOfGovernment.Title ??
            country.Leadership?.Opening.Title ?? "Executive authority", (0.50 + checks / 200.0),
            practice with
            {
                Axes = axes with
                {
                    Competition = competitionLaw,
                    ExecutiveChecks = Math.Min(100, checks + 8),
                    CivilLiberties = Math.Min(100, liberties + 8)
                }
            }, country.InstitutionEvidence is { } historical ? practice with { Axes = historical.Apply(axes) } : practice,
            new(market, social, social + 4, social - 3, social - 1, 24));
    }

    public static PoliticalPreferences Region(PoliticalPreferences national, CountryDefinition country, RegionDefinition region)
    {
        if (region.Preferences is { } observed) return observed;
        var nationalIncome = (country.Opening ?? OpeningStatistics.Default).PurchasingPower;
        var income = region.Opening?.PurchasingPower ?? nationalIncome;
        var adjustment = Math.Clamp(8 * Math.Log(income / nationalIncome) + (region.IndustrialShare - 0.5) * 9, -18, 18);
        return national with
        {
            EconomicFreedom = Score(national.EconomicFreedom + adjustment),
            FamilyChoices = Score(national.FamilyChoices + adjustment / 2),
            GenderRoles = Score(national.GenderRoles + adjustment / 2),
            PersonalChoices = Score(national.PersonalChoices + adjustment / 2),
            SocialChange = Score(national.SocialChange + adjustment / 2),
            Disagreement = Score(national.Disagreement + Math.Abs(adjustment) / 2),
        };
    }

    public static double Score(double value) => Math.Clamp(value, 0, 100);
}
