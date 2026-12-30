using WorldSim.Core;

namespace WorldSim.Simulation;

// Inputs are from the last settlement. A change to a law does not instantly change
// who can obtain a licence, receive news or exchange money.
internal static class AccessModel
{
    private static readonly AccessState Unrestricted = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 1);

    internal static double Implementation(CountryState country) =>
        .2 + .004 * Math.Clamp(country.Society?.Administration ?? 50, 0, 100);

    // In a country without a structural profile, apply just the decisions in
    // force. Implementation takes time, as does dismantling existing checks.
    internal static AccessState? CloseDomestic(CountryState state)
    {
        var orders = state.Directives?.Term == state.GovernmentTerm ? state.Directives : null;
        var last = state.DomesticAccess;
        if (last == null && orders?.Entry == null && orders?.Exit == null && orders?.Residence == null &&
            orders?.Censorship == null && orders?.Rationing == null) return null;
        last ??= Unrestricted;
        var speed = Implementation(state);
        double Move(double from, double to)
        {
            var next = from + (to - from) * speed;
            return Math.Abs(next - to) < .001 ? to : next;
        }
        var press = Move(last.Censorship, (orders?.Censorship ?? 0) / 100d);
        var ration = Move(last.Rationing, (orders?.Rationing ?? 0) / 100d);
        var shortfall = Math.Clamp(state.Development?.Observation.Shortfall ?? 0, 0, 1);
        var fear = Move(last.Fear, press * (1 - (state.Institutions?.Practice.Axes.CivilLiberties ?? 50) / 100));
        var grievance = Move(last.Grievance, fear * (.28 + .55 * shortfall));
        var next = last with
        {
            Entry = Move(last.Entry, (orders?.Entry ?? 0) / 100d),
            Exit = Move(last.Exit, (orders?.Exit ?? 0) / 100d),
            Residence = Move(last.Residence, (orders?.Residence ?? 0) / 100d),
            Rationing = ration,
            Censorship = press,
            Fear = fear,
            Grievance = grievance,
            InformalShare = ration * shortfall * .46
        };
        return next == Unrestricted ? null : next;
    }

    internal static AccessState? Close(CountryDefinition country, CountryState state, WorldState world, double zone)
    {
        if (country.Access is not { } p || state.Institutions is not { HasState: true } government ||
            state.Development is not { } development) return null;
        var last = state.Access ?? AccessState.Open(country)!;
        var orders = state.Directives?.Term == state.GovernmentTerm ? state.Directives : null;
        var speed = orders == null ? .08 : Implementation(state);
        if (orders is { } controls)
            p = p with
            {
                Entry = controls.Entry ?? p.Entry,
                Exit = controls.Exit ?? p.Exit,
                Residence = controls.Residence ?? p.Residence,
                Rationing = controls.Rationing ?? p.Rationing,
                Censorship = controls.Censorship ?? p.Censorship
            };
        static double Adjust(double old, double goal, double speed = .08) =>
            Math.Clamp(old + speed * (Math.Clamp(goal, 0, 1) - old), 0, 1);
        var axes = government.Practice.Axes;
        var start = InstitutionProfiles.Opening(country).Practice.Axes;
        var change = (axes.CivilLiberties - start.CivilLiberties + axes.Competition - start.Competition) / 200;
        var power = state.Politics?.Power;
        var education = development.Education;
        var stress = development.Pressure?.Severity ?? 0;
        var shortage = development.Observation.Shortfall;
        var grid = world.Power?.Countries.GetValueOrDefault(state.Id);
        var outage = grid is { Demand: > 0 } ? grid.Unserved / grid.Demand : 0;
        var repression = Math.Clamp(1 - axes.CivilLiberties / 100, 0, 1);
        var fear = Adjust(last.Fear, repression * (.48 + .42 * last.Censorship + .1 * stress), .14);
        var grievance = Adjust(last.Grievance, fear * (.28 + .6 * stress + .55 * shortage +
            .45 * last.Malnutrition + .3 * outage + .28 * (1 - (power?.Approval ?? state.GovernmentSupport) / 100)), .06);
        var malnutrition = Adjust(last.Malnutrition, shortage, shortage > last.Malnutrition ? .2 : .055);
        var censorship = Adjust(last.Censorship, p.Censorship / 100d - .7 * change + .08 * stress,
            orders?.Censorship == null ? .08 : speed);
        var isolation = Adjust(last.Isolation, 1 - axes.InternationalOpenness / 100 +
            .06 * stress - .08 * zone);
        var planning = Adjust(last.Planning, 1 - axes.MarketCoordination / 100);
        var rationing = Adjust(last.Rationing, (p.Rationing / 100d + .4 * shortage) *
            Math.Min(1, (planning + .1) / (p.Planning / 100d + .1)), orders?.Rationing == null ? .08 : speed);
        var informal = Adjust(last.InformalShare, planning * (.08 + .46 * shortage + .22 * isolation +
            .25 * malnutrition + .12 * outage), .14);
        var external = state.EconomyReport?.External;
        var reserves = external is { ImportsUsd: > 0 } ? external.LiquidUsd / external.ImportsUsd : 4;
        var scarcity = Math.Clamp(1 - reserves / 3, 0, 1);
        var exchange = 1 + isolation * isolation * (2 + 6 * informal + 5 * scarcity);
        var exit = Adjust(last.Exit, p.Exit / 100d - change + .05 * stress, orders?.Exit == null ? .08 : speed);
        var entry = Adjust(last.Entry, p.Entry / 100d + .6 * (isolation - p.Isolation / 100d) - .3 * change,
            orders?.Entry == null ? .08 : speed);
        var domestic = Adjust(last.Residence, p.Residence / 100d - .8 * change, orders?.Residence == null ? .08 : speed);
        var suppliers = state.EconomyReport?.Suppliers ?? [];
        var total = suppliers.Sum(v => v.DeliveredUsd);
        var dependence = total > 0 && p.Patron != null
            ? suppliers.Where(v => v.Supplier == p.Patron).Sum(v => v.DeliveredUsd) / total : 0;
        var confidence = Math.Clamp(1 - .46 * censorship - .23 * fear - .38 * informal + .1 * education, .05, 1);
        var political = world.Migration?.Flows.Where(f => f.FromCountryId == country.Id &&
            f.Id.StartsWith("political-", StringComparison.Ordinal)).Sum(f => f.Moved) ?? 0;
        return new(isolation, exit, entry, domestic, censorship, planning, rationing, fear, grievance, informal,
            .85 * last.ExchangePremium + .15 * exchange, malnutrition, Math.Clamp(outage, 0, 1),
            dependence, confidence, zone, AccessState.CapitalAccess(isolation, zone) * (1 - .75 * scarcity), political);
    }

    internal static double Affinity(Scenario scenario, WorldState world, string from, string to)
    {
        // States created during play have no opening row. A default ImmutableArray
        // cannot be enumerated, but their live bilateral relations still apply.
        var opening = BilateralDiplomacy.Opening(scenario.Security, from, to);
        var current = BilateralDiplomacy.Score(from, to, opening, null, world.Security?.DiplomaticRelations);
        return Math.Min(current.FromFirst, current.FromSecond);
    }

    // Unnecessary rationing is disruptive. Where a large share of households
    // faces shortages, a distribution scheme is a less onerous restriction.
    internal static double RationBurden(CountryState country) =>
        1 / (1 + 8 * Math.Clamp(country.Development?.Observation.Shortfall ?? 0, 0, 1));

    // The opening level of public support already includes customary controls.
    // Use changes in actual practice, not a decree or a new cost for each month.
    // This is a shift in the target to which measured approval gradually moves.
    internal static double ConsentChange(CountryDefinition definition, CountryState country)
    {
        if (country.CivicAccess is not { } current) return 0;
        var opening = definition.Access;
        var liberties = Math.Clamp((country.Institutions?.Practice.Axes.CivilLiberties ?? 50) / 100, 0, 1);
        var press = current.Censorship - (opening?.Censorship ?? 0) / 100d;
        var departure = current.Exit - (opening?.Exit ?? 0) / 100d;
        var residence = current.Residence - (opening?.Residence ?? 0) / 100d;
        var ration = current.Rationing - (opening?.Rationing ?? 0) / 100d;
        var burden = (2 + 6 * liberties) * press + (4 + 4 * liberties) * departure +
            (2 + 2 * liberties) * residence + 6 * ration * RationBurden(country);
        return Math.Clamp(-burden, -18, 18);
    }

    // Structural profiles describe control in the whole media sector. An extra
    // restriction elsewhere acts only on the part still outside state control.
    internal static double MediaControl(CountryState country, double baseline)
    {
        if (country.Access != null) return Math.Clamp(.65 * baseline + 35 * country.Access.Censorship, 0, 100);
        return Math.Clamp(baseline + .35 * (100 - baseline) * (country.DomesticAccess?.Censorship ?? 0), 0, 100);
    }

    internal static double Permission(AccessState? origin, AccessState? target, bool domestic, double affinity,
        bool freeMovement = false, bool openBorder = false)
    {
        if (domestic) return 1 - .85 * (origin?.Residence ?? 0);
        if (origin == null && target == null) return 1;
        var departure = 1 - (origin?.Exit ?? 0);
        var arrival = 1 - (target?.Entry ?? 0);
        var restrictions = Math.Max(origin?.Exit ?? 0, target?.Entry ?? 0);
        // A domestic residence rule, rations, or an entry check in the other
        // direction does not create a visa barrier. A light check must not
        // suddenly expose the entire flow to bilateral restrictions either.
        if (restrictions <= 0) return 1;
        if (affinity < -35 && restrictions > .9) return 0;
        var diplomaticLoss = Math.Clamp(-affinity / 100, 0, restrictions);
        var permission = departure * (.1 + .9 * departure) * arrival * (1 - diplomaticLoss);
        if (restrictions >= .9 || affinity < -35) return permission;
        if (freeMovement) permission += .8 * (1 - permission);
        if (openBorder) permission += .5 * (1 - permission);
        return permission;
    }
}
