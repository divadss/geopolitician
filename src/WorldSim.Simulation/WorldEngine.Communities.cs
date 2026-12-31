using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Core.PopulationGroups;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState RestoreCommunities(WorldState world)
    {
        if (_scenario.Id != "world-2000" || world.Regions[0].Communities != null &&
            world.Countries.All(c => c.Communities != null)) return world;
        var districts = world.Regions.ToBuilder();
        for (var i = 0; i < world.Countries.Length; i++)
        {
            var id = world.Countries[i].Id;
            while (world.Constitution?.States.FirstOrDefault(x => x.Id == id) is { } split) id = split.Parent;
            CommunityPopulation.Seed(_scenario.Countries[i], id, districts, _regionIndex);
        }
        return CloseCommunities(world with { Regions = districts.MoveToImmutable() }, false);
    }

    private static double Percent(double x) => Math.Clamp(x, 0, 100);

    internal static LanguageLaw LocalLaw(LanguageLaw law, ImmutableArray<GroupShare> native, string mode)
    {
        if (mode == "retain") return law;
        var primary = native.Leading().Name;
        if (primary == Other) return law;
        return mode == "single" ? law with { Official = [primary], Offices = 0 } : law with
        {
            Official = [primary, .. native.Where(x => x.Name != Other && x.Name != primary && x.Share >= .05)
                .OrderByDescending(x => x.Share).Select(x => x.Name).Take(10)],
            Offices = Math.Max(75, law.Offices)
        };
    }

    private static LanguageLaw InitialLanguages(CountryState c, CommunityDistrict capital)
    {
        var official = CommunityPopulation.Official(c.Id);
        if (official.Length == 0) official = [capital.Native.Leading().Name];
        var axes = c.Institutions?.Practice.Axes;
        var rights = (int)Math.Round(axes?.CivilLiberties ?? 50);
        var local = (int)Math.Round(axes?.Decentralization ?? 50);
        return new(official, rights, (rights + local) / 2, (rights + 2 * local) / 3);
    }

    internal static CommunityDistrict DistrictMonth(CommunityDistrict d, CountryState c, RegionState r,
        LanguageLaw law, string authority, bool coercion, double autonomy, double paid, bool opening, bool annual, string? primaryNation = null)
    {
        var native = d.Native;
        var nations = d.Nationalities;
        var civil = c.Institutions?.Practice.Axes.CivilLiberties ?? 50;
        var protection = .65 * law.Rights + .35 * civil;
        var local = Math.Clamp(autonomy / 100, 0, 1);
        var education = Math.Clamp(r.EducationCoverage, 0, 1);
        var schools = education * law.Schools / 100;
        var official = law.Official;
        var primary = official[0];
        var integration = d.Authority == authority ? d.Integration : coercion ? 24 : 74;
        var arrived = d.Arrivals;
        if (annual && !coercion && c.Communities is { } previous)
        {
            var youth = Math.Clamp((c.Development?.Ages.Children ?? 0) /
                (double)Math.Max(1L, c.Development?.Observation.Population ?? 1), 0, .6);
            var cohort = youth / 18 * integration / 100;
            var retention = .42 * local + .38 * schools;
            var usual = native.Leading().Name;
            native = CommunityPopulation.Cohort(native, official.Contains(usual) ? usual : primary,
                cohort * (.09 + .65 * arrived) * (1 - retention));
            nations = CommunityPopulation.Cohort(nations, previous.Nationalities.Leading().Name,
                cohort * (.04 + .45 * arrived) * (1 - local) * protection / 100);
        }

        // L2 figures are absolute population shares, excluding native speakers
        // of the same language. Estimate overlap of proficiency among residents
        // without an official mother tongue using conditional probabilities.
        var learned = d.Learned.ToBuilder();
        double missed = 1, recognized = 0;
        for (var i = 0; i < official.Length; i++)
        {
            var name = official[i];
            var first = native.Share(name);
            recognized += first;
            if (first >= 1)
            {
                for (var k = learned.Count - 1; k >= 0; k--) if (learned[k].Name == name) learned.RemoveAt(k);
                continue;
            }
            var position = -1;
            for (var k = 0; k < learned.Count; k++) if (learned[k].Name == name) { position = k; break; }
            var prior = position < 0 ? 0 : learned[position].Share;
            var reach = i == 0 ? .92 - (official.Length > 1 ? .45 * native.Share(official[1]) : 0)
                : Math.Min(.75, .12 + first * .8);
            var target = Math.Clamp(reach * (.34 + .55 * education + .11 * schools), 0, 1) * (1 - first);
            var value = opening ? target : prior + (target - prior) *
                (target > prior ? .006 + .01 * schools + .025 * arrived : .001);
            value = Math.Clamp(value, 0, 1 - first);
            if (position < 0) learned.Add(new(name, value));
            else learned[position] = new(name, value);
            missed *= 1 - value / (1 - first);
        }
        for (var k = 0; k < learned.Count; k++)
        {
            var x = learned[k];
            if (!official.Contains(x.Name))
                learned[k] = new(x.Name, Math.Min(1 - native.Share(x.Name), x.Share * .999));
        }
        var provision = paid * law.Offices / 100 * (.38 + .62 * local);
        var barrier = Percent(100 * (1 - recognized) * missed * (1 - provision));
        var majority = primaryNation ?? c.Communities?.Nationalities.Leading().Name ?? nations.Leading().Name;
        var minority = Math.Max(0, 1 - nations.Share(majority) - nations.Share(Other));
        var discrimination = Math.Max(0, 80 - protection) * minority * (1 - .55 * local);
        var exclusion = Percent(discrimination + .44 * barrier + .19 * (100 - integration));
        var shock = .25 * (100 - integration) + (coercion ? 12 : 0);
        var pressure = Percent(.82 * exclusion + .26 * barrier + shock + .32 * Math.Max(0, 52 - r.Satisfaction));
        var grievance = opening ? pressure : d.Grievance + .12 * (pressure - d.Grievance);
        if (!opening)
        {
            integration = Percent(integration + (100 - integration) * (coercion ? .001 : .004 + .014 * provision +
                .01 * local + .00008 * protection) - .028 * arrived * exclusion);
            arrived *= 1 - (.008 + .016 * schools + .01 * provision) * (1 - .008 * exclusion);
        }
        return new(nations, native, learned.ToImmutable(), authority, integration, 100 * local, barrier,
            exclusion, grievance, arrived);
    }

    private WorldState CloseCommunities(WorldState world, bool advance)
    {
        var countries = world.Countries.ToBuilder();
        var rows = world.Regions.ToBuilder();
        var districts = rows.Select(r => r.Communities!).ToArray();
        var assigned = AccountingRegions(world.Security);
        var owners = CommercialNetwork.AccountingOwners(_regionCountries, assigned);
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var population = Array.ConvertAll(_regions, r => Math.Max(0, r.Population + presence.GetValueOrDefault(r.Id)));
        if (advance) CommunityPopulation.Transfer(_regionIndex, districts, population, owners, world);
        var occupations = (world.Security?.Occupations ?? []).Where(x => x.CessionOn == null && x.WithdrawalOn == null)
            .ToLookup(x => x.RegionId);
        var forced = (world.Security?.Administration ?? []).Where(x => x.Unilateral ||
            x.Basis == RegionalAdministration.CessionBasis).Select(x => x.RegionId).ToHashSet();
        var movements = (world.Constitution?.Order?.Movements ?? []).ToLookup(x => x.Region);
        var players = world.PlayerStates;
        for (var i = 0; i < countries.Count; i++)
        {
            var c = countries[i];
            var indices = assigned?[i] ?? _countryRegions[i].RegionIndexes;
            if (indices.Length == 0 && c.Communities != null) continue;
            var prior = c.Communities;
            var player = players?.States.FirstOrDefault(p => p.Id == c.Id);
            var law = prior?.Law ?? InitialLanguages(c, districts[indices.Length == 0 ? 0 : indices.MaxBy(j => population[j])]);
            var axes = c.Institutions?.Practice.Axes;
            var autonomy = axes?.Decentralization ?? 50;
            if (world.Constitution?.Federations.Any(f => f.Members.Contains(c.Id)) == true ||
                player?.Charter.Structure is "federal" or "confederation") autonomy = Math.Max(autonomy, 68);
            // Non-player legislatures revise policy gradually. An enacted rule
            // gets a full term before the next review. Institutions can change
            // implementation even while statutory rights stay the same.
            if (advance && world.Date.Month == 1 && player?.InOffice != true && axes != null &&
                c.Institutions?.HasState == true && c.Assembly?.Caretaker != true &&
                (law.Reformed == null || world.Date.Year - law.Reformed.Value.Year >= 4))
            {
                var inclusion = c.Politics?.Parties.Where(p => p.Admitted && p.Organization?.Origin == "Minority")
                    .Sum(p => p.Support) ?? 0;
                var mandate = Math.Min(14, inclusion * 1.5);
                static int Adjust(int value, double goal) =>
                    (int)Math.Clamp(value + Math.Round(Math.Clamp((goal - value) * .18, -6, 6)), 0, 100);
                law = law with
                {
                    Rights = Adjust(law.Rights, axes.CivilLiberties + mandate),
                    Schools = Adjust(law.Schools, .5 * (axes.CivilLiberties + autonomy) + mandate),
                    Offices = Adjust(law.Offices, .35 * axes.CivilLiberties + .65 * autonomy + mandate)
                };
            }
            var paid = c.Institutions?.HasState == true ? 1d : 0;
            if (c.PublicAccounts is { Months.Length: > 0 } accounts)
            {
                var provision = accounts.Law.Original.Amount(BudgetChapter.Administration) / 12;
                paid = provision <= 0 || accounts.Law.Status == "Shutdown" ? 0 :
                    paid * Math.Clamp((AdministrationPaid(c) - (player?.Office?.IntelligenceSpending ?? 0)) / provision, 0, 1);
            }
            var principal = prior?.Nationalities.Leading().Name;
            if (principal == null)
            {
                var baseline = new CommunityPopulation.Pool();
                foreach (var j in indices) baseline.Add(districts[j], population[j]);
                principal = baseline.Nations.Leading().Name;
            }
            var pool = new CommunityPopulation.Pool();
            double integration = 0, barrier = 0, exclusion = 0, grievance = 0, selfRule = 0, strongest = 0;
            string? petition = null, constituency = null;
            foreach (var j in indices)
            {
                var r = rows[j];
                var d = districts[j];
                var n = population[j];
                if (advance || prior == null)
                {
                    var occupation = occupations[r.Id].FirstOrDefault();
                    var controller = occupation?.Controller ?? c.Id;
                    var policy = occupation != null && _countryIndex.TryGetValue(controller, out var k)
                        ? world.Countries[k].Communities?.Law ?? law : law;
                    var local = movements[r.Id].FirstOrDefault(m => m.Parent == c.Id);
                    d = DistrictMonth(d, c, r, policy, controller,
                        occupation != null || forced.Contains(r.Id) && d.Authority != c.Id,
                        local == null ? autonomy : .4 * autonomy + 60 * local.Autonomy,
                        paid, prior == null, advance && world.Date.Month == 1, principal);
                    rows[j] = r with
                    {
                        Communities = d,
                        Satisfaction = advance ? Percent(r.Satisfaction - .003 * Math.Max(0, d.Grievance - 22)) : r.Satisfaction
                    };
                }
                pool.Add(d, n);
                integration += n * d.Integration;
                selfRule += n * d.Autonomy;
                barrier += n * d.Barrier;
                exclusion += n * d.Exclusion;
                grievance += n * d.Grievance;
                if (n > 0 && d.Grievance > 18 && d.Exclusion > 8 && d.Grievance > strongest)
                {
                    var group = new GroupShare(Other, 0);
                    foreach (var entry in d.Nationalities)
                        if (entry.Name != Other && entry.Name != principal && entry.Share > group.Share) group = entry;
                    if (group.Share < .08) continue;
                    strongest = d.Grievance;
                    petition = r.Id;
                    constituency = group.Name;
                }
            }
            var total = Math.Max(1, pool.Count);
            // Settled expatriates can press their home government to defend rights
            // abroad. They never enter a second electorate or population ledger.
            double voice = 0;
            foreach (var link in c.Progress?.Diaspora ?? [])
                if (_countryIndex.TryGetValue(link.Host, out var h) &&
                    world.Countries[h].Communities is { } host)
                    voice += Math.Max(0, link.Residents - link.Integrating) / total *
                        Math.Max(0, host.Exclusion - 4) * (.5 + .005 * (axes?.CivilLiberties ?? 50));
            var report = new CommunityReport(pool.Nations, pool.Native, pool.Learned, law, integration / total,
                selfRule / total, barrier / total, exclusion / total, grievance / total, 100 * voice / (10 + voice),
                petition, constituency);
            countries[i] = c with { Communities = report };
            if (players != null && player != null)
            {
                var demand = 1 - report.Native.Share(law.Official[0]);
                players = players with { States = players.States.Replace(player, player with { LanguageDemand = Math.Clamp(demand, 0, 1) }) };
            }
        }
        return world with { Countries = countries.MoveToImmutable(), Regions = rows.MoveToImmutable(), PlayerStates = players };
    }
}
