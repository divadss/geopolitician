using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct UnrestSignal(string Region, long Residents, double Unrest, double Tension, int Months)
{
    internal bool Acute => Unrest >= .65 && Months >= 2;
}

internal static partial class RegimeCalendar
{
    private sealed partial class ReviewMonth
    {
        private PublicOrderState? publicOrder;
        private DomesticOrders? Orders => country.Directives?.Term == country.GovernmentTerm ? country.Directives : null;

        private static double Remember(double previous, double impact) =>
            Clamp(previous + Math.Max(0, impact) * (1 - previous / 100) + Math.Min(0, impact));

        private void ReviewPublicOrder()
        {
            if (country.PublicOrder is not { } old) return;
            var districts = ImmutableArray.CreateBuilder<PublicOrderDistrict>();
            foreach (var area in old.Districts)
            {
                var held = area.Detained / 2;
                var memory = area.Memory * .985;
                if (memory < .1 && held == 0) continue;
                districts.Add(new(area.Region, memory, held, area.CustodyLoss * .5 * (held > 0 ? 1 : 0), 0, null));
            }
            publicOrder = new(date, old.Memory * .985, old.Radicalization * .94,
                old.SanctionsUntil > date ? old.SanctionsUntil : null, districts.DrainToImmutable(), old.Last);
        }

        // A short-lived regional dispute can require a decision without a general
        // strike or a national movement. Draw once per country, so finer maps do
        // not create more opportunities. Only governed, inhabited areas qualify.
        private UnrestSignal? LocalProtest()
        {
            if (input.Districts.IsDefaultOrEmpty) return null;
            var movement = country.PublicAffairs?.Campaign;
            var organized = movement?.Organized == true;
            var restrictions = 1 - (Axes.Competition + Axes.CivilLiberties) / 200;
            var grievance = Math.Clamp((power.Corruption + 100 - power.Legitimacy - 55) / 100 +
                .004 * strain + .12 * restrictions, 0, 1);
            double population = 0, weight = 0;
            UnrestSignal? centre = null;
            var acute = false;
            foreach (var area in input.Districts)
            {
                if (area.Residents < 2) continue;
                population += area.Residents;
                if (area.Acute && !acute)
                {
                    acute = true;
                    weight = 0;
                }
                if (acute && !area.Acute) continue;
                var share = Math.Sqrt(area.Residents) * (.25 + area.Tension + area.Unrest +
                    (organized && movement!.Districts.Contains(area.Region) ? 1 : 0));
                weight += share;
                if (weight == share || Draw("district dispute/" + area.Region) < share / weight) centre = area;
            }
            if (centre is not { } site) return null;
            if (acute && !(publicOrder?.Last?.On > date.AddMonths(-3))) return site;
            if (grievance < .14 && !organized && site.Tension < .4 && g.Protest < 30) return null;
            var reach = Math.Clamp(.66 + .28 * Math.Log10(population / 1e6), .02, 1.35);
            var chance = reach * (.025 + .39 * grievance + .12 * site.Tension +
                .001 * g.Protest + (organized ? .14 : 0));
            if (Draw("regional dispute") >= Math.Min(.70, chance)) return null;
            // A new flashpoint is an input for this review only. It never writes
            // fictitious months of disorder into the regional resilience series.
            var pressure = Math.Min(1, .34 + .22 * grievance + .60 * Draw("dispute pressure"));
            return site with { Unrest = Math.Max(site.Unrest, pressure) };
        }

        private string AutomaticResponse(bool acute, bool mandate, bool local)
        {
            var restrictions = 1 - Axes.CivilLiberties / 100;
            var coercion = local ? .06 + .69 * restrictions + .002 * g.SecurityLoyalty :
                (100 - Axes.CivilLiberties) * g.SecurityLoyalty / 9200;
            if (Draw("police") < coercion)
            {
                var reliance = .33 + .003 * (100 - Axes.CivilianControl) + (g.Military ? .14 : 0);
                return acute && input.Army && mandate && Draw("army aid") < reliance
                    ? "militaryAid" : "policing";
            }
            return Draw("compromise") < .26 && g.Resilience > 35 ? "concessions" : "dialogue";
        }

        private bool RespondToUnrest(UnrestSignal? incident)
        {
            var local = incident.HasValue;
            var areas = input.Districts.IsDefault
                ? [.. def.Regions.Select(r => new UnrestSignal(r.Id, r.Population, 0, 0, 0))]
                : input.Districts;
            var active = incident is { } site ? [site] : areas.Where(x => x.Residents > 1).ToArray();
            if (active.Length == 0) return false;
            var severe = g.Protest >= 68 && !local || active.Any(x => x.Unrest >= .78);
            var emergency = g.Emergency is { Cause: EmergencyCause.PublicOrder or EmergencyCause.CivilConflict } law && law.Applies(date);
            var mandate = g.Military || !g.Democracy && Axes.CivilLiberties < 45 || emergency;
            var response = Orders?.UnrestOnce ?? Orders?.UnrestStrategy ?? AutomaticResponse(severe, mandate, local);
            string? constraint = null;
            if (response == "militaryAid")
            {
                constraint = !input.Army || input.Force is { ActivePersonnel: null or <= 0 } ? "noArmy" :
                    !mandate || !severe ? "noMandate" :
                    Draw("domestic service") > (.25 + .0075 * g.ArmyLoyalty) ? "refusal" : null;
                if (constraint != null) response = "policing";
            }
            if (response == "policing" && country.Safety is { PoliceFte: < 1 })
            {
                constraint ??= "noPolice";
                response = "dialogue";
            }
            var military = response == "militaryAid";
            var force = military || response == "policing";
            var concession = response == "concessions";
            var curfew = force && mandate && severe && Orders?.Curfew != "noCurfew" &&
                (Orders?.Curfew == "allowCurfew" || military || emergency);
            var trust = country.Safety?.PoliceTrust ?? 50;
            var success = force
                ? .20 + .005 * g.SecurityLoyalty + (military ? .002 * (input.Force?.Readiness ?? 75) : 0) + (curfew ? .05 : 0)
                : .08 + .0025 * power.Legitimacy + .002 * g.Resilience + (concession ? .21 : 0);
            var violence = .001 * (100 - Axes.CivilLiberties) + .001 * (100 - trust) +
                .001 * (publicOrder?.Radicalization ?? 0);
            var escalation = force && Draw("violent clashes") < Math.Clamp((military ? .55 : .32) + violence, 0, .95);
            var lethal = escalation && Draw("lethal incident") < (military ? .56 : .31);
            // Caseload belongs to an incident, not to the total population of
            // the state. A shared shock allows many small and a few very large
            // events. Allocate a national event across the participating regions.
            var variation = Math.Sqrt(-2 * Math.Log(Math.Max(1e-9, Draw("incident scale")))) *
                Math.Cos(2 * Math.PI * Draw("incident spread"));
            var size = Math.Exp(1.48 * Math.Clamp(variation, -2.7, 3.4));
            var settled = Draw("unrest outcome") < Math.Clamp(success - .002 * (publicOrder?.Radicalization ?? 0), .05, .94);
            var districts = (publicOrder?.Districts ?? []).ToDictionary(x => x.Region);
            var impacts = ImmutableArray.CreateBuilder<UnrestImpact>();
            var peak = 0d;
            var national = local ? 0 : g.Protest / 100;
            var centre = active.MaxBy(x => x.Unrest + x.Tension + Draw("protest centre/" + x.Region)).Region;
            var total = areas.Sum(x => (double)x.Residents);
            var exposed = 0d;
            var footprint = active.Sum(x => Math.Sqrt(x.Residents));
            var scale = local ? Math.Min(.35, active[0].Residents / total) : 1;
            foreach (var area in active)
            {
                var intensity = Math.Clamp(.72 * national + .20 * area.Tension + .65 * area.Unrest +
                    .26 * (Draw("local protest/" + area.Region) - .5), 0, 1);
                if (!local && area.Region != centre && area.Unrest < .35 &&
                    Draw("protest reach/" + area.Region) > intensity + .12) continue;
                var prior = districts.GetValueOrDefault(area.Region);
                var available = Math.Max(0, area.Residents - (prior?.Detained ?? 0) - 1);
                // Aggregate exposure, not a head count of the whole movement. Stochastic
                // rounding keeps rare consequences possible without a minimum death toll.
                long Count(double n, string key) => (long)Math.Floor(n + Draw(key + "/" + area.Region));
                var severity = force ? intensity * (military ? 1 : .47) *
                    (1.1 - .004 * trust - .004 * Axes.CivilLiberties) * (.5 + Draw("abuse/" + area.Region)) : 0;
                var share = Math.Sqrt(area.Residents) / footprint;
                var exposure = Math.Min(1, Math.Sqrt(available / 100000d)) * share * (local ? 1 : 2);
                var scope = exposure * size * intensity;
                var deaths = lethal ? Math.Min(available, Count(scope * (military ? 6 : 3.5), "fatalities")) : 0;
                var injuries = escalation ? Math.Min(available - deaths, Count(scope * 17, "injuries")) : 0;
                var arrests = Math.Min(available - deaths - injuries, Count(exposure * Math.Sqrt(size) * severity * 140, "arrests"));
                var detained = (prior?.Detained ?? 0) + arrests;
                var renewal = country.PublicOrder?.Districts.FirstOrDefault(x => x.Region == area.Region)?.CurfewUntil == date;
                var restricted = curfew && intensity >= (renewal ? .78 : .58);
                if (!escalation) severity *= .36;
                var memory = Remember(prior?.Memory ?? 0, 27 * severity - (concession && settled ? 3 : 0));
                var custody = Math.Min(.1, (double)detained / area.Residents);
                districts[area.Region] = new(area.Region, memory, detained, custody,
                    (settled ? .28 : force ? -.07 : .03) * intensity, restricted ? date.AddMonths(1) : null, restricted ? .08 * intensity : 0);
                impacts.Add(new(area.Region, intensity, arrests, injuries, deaths, restricted));
                peak = Math.Max(peak, severity);
                exposed += severity * area.Residents / total;
            }
            var harm = .55 * exposed + .45 * peak * (local ? .45 + scale : 1);
            var radicalization = Remember(publicOrder?.Radicalization ?? 0, harm * (settled ? 15 : 24)
                - (settled && !force ? concession ? 7 : 4 : 0));
            var memoryIndex = Remember(publicOrder?.Memory ?? 0, 20 * harm);
            var sanction = escalation && publicOrder?.SanctionsUntil == null && impacts.Sum(x => x.Deaths) > 0 &&
                Draw("rights sanctions") < Math.Clamp(1.2 * (peak - .43) + .003 * memoryIndex, 0, .8);
            var report = new UnrestReport(date, response, local, settled, constraint, sanction, impacts.DrainToImmutable());
            publicOrder = new(date, memoryIndex, radicalization, sanction ? date.AddMonths(6) : publicOrder?.SanctionsUntil,
                [.. districts.Values], report);
            var relief = settled ? (force ? 16 : concession ? 13 : 7) : (force ? -5 : 0);
            var remaining = Clamp(g.Protest - scale * relief);
            var organizers = Clamp(g.Organization - (force && settled ? 7 * scale : 0));
            var dispersed = !local && settled && (remaining < 51 || organizers < 36);
            var stopped = !local && settled && g.StrikeMonths > 0 && (dispersed || concession || force && Draw("strike dispersal") < success);
            g = g with
            {
                Protest = remaining,
                Organization = organizers,
                ArmyLoyalty = Clamp(g.ArmyLoyalty - (military ? 1 + 3 * scale : constraint == "refusal" ? 2 : 0)),
                MobilizedMonths = dispersed ? 0 : g.MobilizedMonths,
                StrikeMonths = stopped ? 0 : g.StrikeMonths,
                LastStrikeEnd = stopped ? date : g.LastStrikeEnd
            };
            result = result with
            {
                GovernmentSupport = Clamp(result.GovernmentSupport - 6 * harm +
                scale * (concession ? -1.5 : settled && !force ? .8 : 0))
            };
            if (force && result.Safety is { } police)
                result = result with { Safety = police with { PoliceTrust = Clamp(police.PoliceTrust - 4 * harm) } };
            if (force) Shift(0, -3 * harm * scale, -1.6 * harm * scale);
            var previous = country.PublicOrder?.Last;
            if (force || previous?.Response != response || previous.On != date.AddMonths(-1) || previous.Settled != settled)
                Record(force ? settled ? "Demonstrations suppressed" : "Clashes during demonstrations" :
                    concession ? "Concessions to protesters" : "Talks with protesters");
            if (sanction) Record("Sanctions over repression");
            return settled;
        }
    }
}
