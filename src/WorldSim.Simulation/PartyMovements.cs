using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    private void Movements(List<PoliticalParty> list, AssemblyState chamber, PowerBalance power, string issue, double memory)
    {
        bool transferable = Charter.FreeMandate && chamber is { Provisional: false, Constituent: false, Premier: null, Pending: null, Caretaker: false } &&
            state.ElectionCycle is { ReviewOn: null, RerunOrderedOn: null, SuspendedOn: null };
        bool Protected(PoliticalParty p) => !transferable && chamber.Seats.ContainsKey(p.Id) || chamber.Cabinet?.Contains(p.Id) == true ||
            chamber.Pending?.Parties.Contains(p.Id) == true || chamber.Pending?.Confidence?.Parties.Contains(p.Id) == true ||
            chamber.Confidence?.Parties.Contains(p.Id) == true || prior?.Senate?.ContainsKey(p.Id) == true ||
            p.Id == Incumbent || p.Id.StartsWith("civic-", StringComparison.Ordinal);
        // A small national share can still finance a viable district
        // organization. Reassess local support, including after secession.
        bool LocalSupport(PoliticalParty party)
        {
            if (prior == null || party.Organization is { WeakMonths: >= 24 }) return false;
            var index = -1;
            for (var i = 0; i < prior.Parties.Length; i++)
                if (prior.Parties[i].Id == party.Id) { index = i; break; }
            if (index < 0) return false;
            foreach (var region in prior.Regions)
                if (region.Eligible > 0 && region.Support.Length > index && region.Support[index] >= 5) return true;
            return false;
        }
        var weak = list.Where(p => p.Support < 2 && !Protected(p) && !LocalSupport(p) &&
            (p.Support < .55 || p.Organization?.WeakMonths >= 12 || p.Organization?.MemberAge > 65 ||
             Draw("decline" + p.Id) < .15)).MinBy(p => p.Support);
        if (weak is not null && list.Count > 2)
        {
            var partner = list.Where(p => p != weak && p.Admitted && !p.Id.StartsWith("civic-", StringComparison.Ordinal)).MinBy(p => weak.Program.Distance(p.Program));
            var merge = partner != null && weak.Program.Distance(partner.Program) < 14 && (Previous?.Trust(weak.Id, partner.Id) ?? 50) > 40;
            if (!merge && chamber.Seats.ContainsKey(weak.Id)) return;
            if (merge && partner != null)
            {
                var branch = partner.Organization;
                if (branch != null && weak.Organization is { } source)
                    branch = branch with { Members = branch.Members + source.Members, Cash = branch.Cash + source.Cash, Debt = branch.Debt + source.Debt };
                list[list.IndexOf(partner)] = partner with { Base = partner.Base + weak.Base, Support = partner.Support + weak.Support, Organization = branch };
                mergers[weak.Id] = partner.Id;
                Record("Merger", $"{weak.Name} joined {partner.Name}.");
            }
            else Record("Dissolution", $"{weak.Name} dissolved.");
            retired.Add(new(weak.Id, weak.Name, weak.Family, weak.Program, merge ? "Merger" : "Dissolution",
                weak.Organization?.Since ?? date, date));
            list.Remove(weak);
        }

        var parent = list.Where(p => p.Support > 12 && p.Admitted && !p.Id.StartsWith("civic-", StringComparison.Ordinal)).MinBy(p => p.Cohesion);
        var opening = power.Competition >= 46 && list.Count(p => p.Admitted && !p.Id.StartsWith("civic-", StringComparison.Ordinal)) == 1 &&
            (country.Regime.Contains("autocracy", StringComparison.OrdinalIgnoreCase) || Profile(country).Regime == "Single-party state");
        var excluded = prior?.Regions.MaxBy(r => 100 - r.Authority);
        var discontent = Math.Max(0, 60 - memory);
        var space = 2 + Math.Log10(Math.Max(10, society.Observation.Population)) * (system.Method == "Plurality" ? .55 : 1.1);
        var probability = (.042 + discontent * .003 + Math.Max(0, 60 - (parent?.Cohesion ?? 60)) * .007 +
            Math.Max(0, power.Corruption - 60) * .002) * Math.Clamp(space / list.Count, .18, 1);
        if (!opening && Draw("entry") >= probability) return;
        var restore = Previous?.Archive.Where(a => a.Reason == "Dissolution" && a.Until.AddYears(2) <= date &&
            list.All(p => p.Id != a.Id && p.Name != a.Name)).MaxBy(a => a.Until);
        if (restore != null && (opening || Draw("restore") < .32))
        {
            var revived = CreateParty(restore.Id, new(restore.Name, restore.Family), 1.5) with { Program = restore.Platform, Base = 1.5, Support = 1.5 };
            list.Add(revived with { Organization = Found(revived, "Restored") });
            Record("Restoration", $"{restore.Name} returned.");
            return;
        }
        var split = parent is { Cohesion: < 56 };
        var local = excluded != null && prior!.Regions.Length > 1 && (excluded.Authority < 54 || Draw("local") < .16);
        var kind = split ? "Split" : local ? (excluded!.Authority < 39 && axes.Decentralization < 45 ? "Separatist" : "Regional") :
            power.Corruption > 55 || prior?.History.TakeLast(4).Any(e => e.Kind == "Public inquiry") == true ? "Anti-corruption" :
            discontent > 13 ? "Protest" : parent?.Leader.Appeal > 71 || Draw("personal") < .11 ? "Personalist" :
            issue is "Employment" or "Housing" or "Inequality" ? "Labour" :
            issue == "Public debt" ? "Liberal" : Draw("green") < .45 ? "Green" : "Conservative";
        if (!split && power.Competition >= 50 && axes.CivilLiberties >= 45 &&
            Draw("limited government") < .035 + .08 * state.IncomeTaxRate + .0007 * Math.Max(0, power.Corruption - 40))
            kind = Draw("voluntary government") < .17 ? "Anarcho-capitalist" : "Libertarian";
        var cause = state.Communities;
        if (!split && cause is { Petition: { } home, Constituency: not null } &&
            prior?.Regions.FirstOrDefault(x => x.Id == home) is { } district &&
            !list.Any(p => p.Organization is { Origin: "Minority" } org && org.Home == home) &&
            Draw("minority-platform") < .42)
        {
            kind = "Minority";
            local = true;
            excluded = district;
        }
        var part = split ? Math.Clamp(.06 + (60 - parent!.Cohesion) * .004 + Draw("secession") * .17, .08, .45) : 0;
        var share = split ? parent!.Support * part : Math.Min(6, 1 + .07 * discontent + 2.2 * Draw("entry-size"));
        var id = $"movement-{date.Year}";
        var family = kind switch
        {
            "Split" => parent!.Family,
            "Labour" => 30,
            "Green" => 10,
            "Liberal" or "Anti-corruption" or "Libertarian" or "Anarcho-capitalist" => 40,
            "Conservative" => 60,
            "Separatist" => 70,
            "Minority" => 90,
            "Protest" => 20,
            _ => null
        };
        var title = kind == "Minority" ? $"Hnutí za rovná práva · {cause!.Constituency} ({excluded!.Name})"
            : MovementName(kind, local && !split ? excluded?.Name : null);
        var created = CreateParty(id, new(title, family), share);
        if (split)
        {
            var sourceParty = parent!;
            var branch = sourceParty.Organization;
            var members = (long)Math.Round((branch?.Members ?? 0) * part);
            list[list.IndexOf(sourceParty)] = sourceParty with
            {
                Base = sourceParty.Base * (1 - part),
                Support = sourceParty.Support - share,
                Organization = branch is null ? null : branch with { Members = branch.Members - members }
            };
            splits[id] = (sourceParty.Id, part);
            created = created with
            {
                Program = sourceParty.Program with
                {
                    Progress = sourceParty.ReformWing,
                    Liberties = Score(sourceParty.Program.Liberties + 18),
                    Welfare = Score(sourceParty.Program.Welfare + 9)
                }
            };
            created = created with { Organization = Found(created, kind, parent: sourceParty.Id) with { Members = members } };
            Record("Party split", $"{created.Name} left {sourceParty.Name}.");
        }
        else
        {
            if (kind is "Libertarian" or "Anarcho-capitalist")
                created = created with { Program = ContractReforms.Platform(created.Program, kind == "Anarcho-capitalist") };
            if (kind == "Minority") created = created with { Program = created.Program with { Liberties = 88 } };
            if (local) created = created with { Program = created.Program with { Devolution = kind == "Separatist" ? 99 : 87 } };
            // Anti-system entrants can emerge on either economic wing in a polarized electorate.
            if (kind is "Protest" or "Personalist" && Draw("anti-system") <
                Math.Clamp(.004 * discontent + .24 * (prior?.Direction?.Polarization ?? 0), 0, .45))
            {
                var market = Draw("economic wing") < .5 ? 13 : 87;
                created = created with
                {
                    Program = created.Program with
                    {
                        Liberties = 8 + 18 * Draw("pluralism"),
                        Market = market,
                        Taxes = 100 - market,
                        Welfare = 100 - market,
                        Integration = 20,
                        Defence = 45 + 50 * Draw("militancy")
                    }
                };
            }
            if (kind == "Anti-corruption") created = created with { Program = created.Program with { Liberties = 88 } };
            if (kind == "Personalist") created = created with { Leader = created.Leader with { Appeal = 83 } };
            created = created with { Organization = Found(created, kind, local ? excluded?.Id : null) };
            Record("New party", $"{created.Name} · {kind}");
        }
        list.Add(created);
    }

    private string MovementName(string kind, string? home)
    {
        if (kind is "Libertarian" or "Anarcho-capitalist")
            return $"{kind} · {home ?? country.Name} {date.Year}";
        var roots = country.Id switch
        {
            "CZE" => "Reformní klub|Hnutí regionů|Nezávislost|Čistá politika|Hlas občanů|Nová cesta|Práce a solidarita|Svobodná volba|Zelená budoucnost|Tradice",
            "DEU" or "AUT" => "Reformbund|Heimatliste|Unabhängigkeit|Transparenz|Bürgerstimme|Neuer Weg|Arbeit|Freiheit|Grüne Zukunft|Werteunion",
            "FRA" or "SEN" or "CIV" or "MLI" or "COD" => "Réforme|Régions|Indépendance|Intégrité|Voix citoyenne|Renouveau|Travail|Liberté|Écologie|Tradition",
            "ESP" or "ARG" or "CHL" or "COL" or "MEX" or "PER" or "VEN" => "Reforma|Regiones|Independencia|Transparencia|Voz ciudadana|Nuevo camino|Trabajo|Libertad|Futuro verde|Tradición",
            "BRA" or "PRT" or "AGO" or "MOZ" => "Reforma|Regiões|Independência|Transparência|Voz popular|Novo rumo|Trabalho|Liberdade|Futuro verde|Tradição",
            "RUS" or "BLR" => "Реформа|Регионы|Независимость|Честность|Голос народа|Новый путь|Труд|Свобода|Зелёный путь|Традиция",
            "CHN" or "TWN" => "改革联盟|地方联盟|独立阵线|廉政党|民声党|新路线|劳动党|自由党|绿党|传统联盟",
            "IND" => "सुधार मंच|क्षेत्रीय मोर्चा|स्वतंत्रता|पारदर्शिता|जन आवाज़|नयी राह|श्रम|उदार मंच|हरित दल|परंपरा",
            "JPN" => "改革会|地域連合|独立の会|公正党|市民の声|新しい道|労働党|自由党|緑の未来|伝統党",
            "ITA" => "Riforma|Regioni|Indipendenza|Trasparenza|Voce civica|Rinnovamento|Lavoro|Libertà|Futuro verde|Tradizione",
            "SVK" => "Reformný klub|Regióny|Nezávislosť|Poctivá politika|Hlas ľudu|Nový smer|Práca|Sloboda|Zelená budúcnosť|Tradícia",
            "POL" => "Reforma|Regiony|Niepodległość|Uczciwość|Głos obywateli|Nowa droga|Praca|Wolność|Zielona przyszłość|Tradycja",
            _ => "Reform group|Regional front|Independence league|Integrity alliance|People’s voice|New path|Labour alliance|Liberal union|Green future|Traditional union"
        };
        var index = kind switch
        {
            "Split" => 0,
            "Regional" => 1,
            "Separatist" => 2,
            "Anti-corruption" => 3,
            "Protest" => 4,
            "Personalist" => 5,
            "Labour" => 6,
            "Liberal" => 7,
            "Green" => 8,
            _ => 9
        };
        return $"{roots.Split('|')[index]} · {home ?? country.Name} {date.Year}";
    }

    private bool ProvincialThreshold =>
        system.Threshold > 0 && country.Assembly?.Map?.ClosedLists is { } law &&
        prior?.Power.CharterAdopted == null && state.Institutions?.Government?.NewConstitution != true &&
        state.Assembly is { } chamber &&
        law.Applies(system, prior?.Regions ?? default, chamber.OrdinarySize(system.Act));

    private void JointLists(List<PoliticalParty> list)
    {
        if (system.Method is not ("D’Hondt" or "Sainte-Laguë" or "Parallel")) return;
        if (country.Assembly?.Map?.Adjustment is { } threshold && state.Assembly is { } house &&
            prior?.Power.CharterAdopted == null && state.Institutions?.Government?.NewConstitution != true &&
            prior != null && threshold.Applies(system, prior.Regions, house.OrdinarySize(system.Act))) return;
        var local = ProvincialThreshold;
        for (var i = 0; i < list.Count; i++)
        {
            var p = list[i];
            if (!p.Admitted || !local && p.Support >= system.Threshold || p.Organization?.ListPartner != null) continue;
            var match = list.Where(q => q != p && q.Admitted && q.Organization?.ListPartner == null &&
                (local ? RegionalLists.SharedDistrict(prior, p.Id, q.Id, system.Threshold)
                    : q.Support < system.Threshold * 1.6 && q.Support + p.Support >= system.Threshold) &&
                (Previous?.Trust(q.Id, p.Id) ?? 50) > 48).MinBy(q => p.Program.Distance(q.Program));
            if (match == null || p.Program.Distance(match.Program) > 14) continue;
            list[i] = p with { Organization = p.Organization! with { ListPartner = match.Id } };
            list[list.IndexOf(match)] = match with { Organization = match.Organization! with { ListPartner = p.Id } };
        }
    }
}
