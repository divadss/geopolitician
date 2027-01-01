using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static CountryState PoliticalShock(CountryState c, double loss)
    {
        if (c.Institutions?.Government is not { } g) return c;
        var life = c.Politics;
        return c with
        {
            GovernmentSupport = Math.Max(0, c.GovernmentSupport - loss),
            Politics = life == null ? null : life with
            {
                Trust = Math.Max(0, life.Trust - loss),
                Power = life.Power with { Stability = Math.Max(0, life.Power.Stability - loss) }
            },
            Institutions = c.Institutions with
            {
                Government = g with
                {
                    Protest = Math.Min(100, g.Protest + 1.5 * loss),
                    Resilience = Math.Max(0, g.Resilience - loss)
                }
            }
        };
    }

    internal static CountryState Influence(CountryState host, string kind)
    {
        var b = host.Bureau!;
        var g = host.Institutions?.Government;
        if (kind == "coup" && g != null)
            return host with
            {
                Bureau = b with { Subversion = Math.Min(30, b.Subversion + 14) },
                Institutions = host.Institutions! with
                {
                    Government = g with
                    {
                        OfficerAmbition = Math.Min(100, g.OfficerAmbition + 5),
                        ArmyLoyalty = Math.Max(0, g.ArmyLoyalty - 3)
                    }
                }
            };
        if (kind is "party" or "opposition" or "election" && host.Politics is { } life)
        {
            var opposition = life.Parties.Where(x => x.Admitted && x.Id != g?.GoverningParty &&
                host.Assembly?.Cabinet?.Contains(x.Id) != true).MaxBy(x => x.Support);
            if (opposition != null)
            {
                var changed = kind switch
                {
                    "party" => opposition with
                    {
                        Campaign = Math.Min(100, opposition.Campaign + 5),
                        Organization = opposition.Organization is { } org ? org with
                        {
                            Cash = org.Cash + .15 * Math.Min(org.Members, Math.Max(0, org.Spending))
                        } : null
                    },
                    "opposition" => opposition with
                    {
                        Cohesion = Math.Min(100, opposition.Cohesion + 3),
                        Credibility = Math.Min(100, opposition.Credibility + 2)
                    },
                    _ => opposition with
                    {
                        Campaign = Math.Min(100, opposition.Campaign + 3),
                        Credibility = Math.Min(100, opposition.Credibility + 3)
                    }
                };
                return host with { Politics = life with { Parties = life.Parties.Replace(opposition, changed) } };
            }
        }
        return PoliticalShock(host, kind == "protest" ? 2 : 1) with
        {
            Bureau = b with { Unrest = Math.Min(30, b.Unrest + (kind == "protest" ? 12 : 6)) }
        };
    }

    // Optional CLI observer. Only the audit receives conditional probabilities, never the player API.
    internal Action<ThreatReview>? ObserveThreats { get; init; }
    internal readonly record struct ThreatReview(string Country, double ExpectedPlots, double ExpectedLeaderAttempts,
        double ExpectedLeaderDeaths, bool LeaderTarget);

    // All political offices, including intercepted plots. The M5 catalogue covers only fatal succession.
    internal const double AnnualPlotRisk = .035;
    private const double FatalShare = .25;
    private static double Interception(ServiceSkills skills) => .16 + .005 * skills.Guard + .002 * skills.Counter;

    internal static double ViolenceRisk(CountryState c, bool extremist, bool war, double annual)
    {
        var safety = c.Safety?.SenseOfSafety ?? 55;
        var polarization = c.Politics?.Direction?.Polarization ?? 0;
        var protest = c.Institutions?.Government?.Protest ?? 0;
        var tension = .55 + Math.Max(0, 60 - safety) / 30 + polarization +
            Math.Max(0, 45 - c.GovernmentSupport) / 40 + protest / 80 + (extremist ? 1.3 : 0) +
            (war ? .8 : 0) + (c.Bureau?.Unrest ?? 0) / 30d;
        return Math.Clamp(annual * tension * (1.25 - .009 * (c.Bureau?.Skills?.Guard ?? 0)), 0, .15);
    }

    // Threats arise from domestic conditions, not a player-selected target.
    private CountryState PoliticalViolence(EventDefinition rule, CountryState c, DateOnly date, bool extremist, bool war,
        ImmutableArray<WorldEvent>.Builder events, List<(string, string, bool)> vacancies,
        Action<ThreatReview>? audit)
    {
        if (c.Institutions?.Government is not { } g || c.Bureau is not { Skills: { } skills } b ||
            b.IncapacitatedUntil > date || b.LastAttack is { } previous && date.DayNumber - previous.DayNumber < 180)
            return c;
        double Draw(string key) => ServiceDraw(date, c.Id, key);
        var risk = ViolenceRisk(c, extremist, war, AnnualPlotRisk);
        var probability = 1 - Math.Pow(1 - risk, 1d / 12);
        var attack = Draw("political violence") < probability;
        if (!attack && audit == null) return c;
        var fatalEligible = b.LastFatal == null || date.AddMonths(-rule.CooldownMonths) >= b.LastFatal.Value;
        var sovereign = g.Charter?.SovereignExecutive == true && g.Crown is { Health: > 0 } &&
            g.Charter.Crown?.Rule != SuccessionLaw.ExOfficio;
        var separate = GovernmentMarket.SeparatePresident(c) && g.Indirect?.Acting != true && g.Presidency?.Acting != true;
        var royal = !sovereign && g.Crown is { Health: > 0 } && g.Charter?.Crown?.Rule != SuccessionLaw.ExOfficio;
        var opposition = c.Politics?.Parties.Any(p => p.Admitted && p.Id != g.GoverningParty &&
            c.Assembly?.Cabinet?.Contains(p.Id) != true) == true;
        var ministers = c.Politics?.Ministers ?? [];
        // Absent offices contribute no weight. A ceremonial president is separate from the executive.
        var ministerWeight = ministers.IsEmpty ? 0 : .22;
        var headWeight = separate || royal ? .12 : 0;
        var oppositionWeight = opposition ? .20 : 0;
        var leaderWeight = 1 - ministerWeight - headWeight - oppositionWeight;
        var draw = Draw("office");
        var leader = draw < leaderWeight;
        if (audit != null)
        {
            var attempts = probability * leaderWeight * (1 - Interception(skills));
            audit(new(c.Id, probability, attempts, fatalEligible ? attempts * FatalShare : 0, attack && leader));
        }
        if (!attack) return c;
        var role = leader ? sovereign ? "crown" : "executive" :
            draw < leaderWeight + ministerWeight ? ministers[(int)(Draw("minister") * ministers.Length)].Office :
            draw < leaderWeight + ministerWeight + headWeight ? separate ? "presidency" : "crown" : "opposition";
        var outcome = ViolenceOutcome(skills, Draw("guard"), Draw("severity"), fatalEligible);
        return ApplyViolence(c, date, role, outcome, extremist, events, vacancies);
    }

    internal static string ViolenceOutcome(ServiceSkills skills, double guard, double severity, bool fatalEligible) =>
        guard < Interception(skills) ? "prevented" :
        fatalEligible && severity < FatalShare ? "fatal" : severity < .55 ? "injury" : "miss";

    internal static CountryState ApplyViolence(CountryState c, DateOnly date, string role, string outcome,
        bool extremist, ImmutableArray<WorldEvent>.Builder events, List<(string, string, bool)> vacancies)
    {
        var fatal = outcome == "fatal";
        var injury = outcome == "injury";
        var bureau = Bureau.Open(c);
        var title = outcome switch
        {
            "fatal" => "Politický atentát",
            "injury" => "Zranění při atentátu",
            "miss" => "Atentát bez zranění",
            _ => "Zmařený pokus o atentát"
        };
        var function = role switch
        {
            "executive" => "vedení vlády",
            "presidency" => "prezidentský úřad",
            "opposition" => "vedení opozice",
            "crown" => "panovnický úřad",
            _ => "ministerstvo"
        };
        var text = fatal ? "Probíhá předání pravomocí." : injury ? "Pravomoci dočasně přebírá zástupce." :
            outcome == "miss" ? "Útok nezpůsobil zranění." : "Ochrana útoku zabránila.";
        events.Add(new($"{date:yyyyMMdd}/politics/{c.Id}", "political_" + outcome, date, c.Id, null,
            title, $"Cílem bylo {function}. {text}", null));
        var b = OpenCase(bureau, date, c.Id, extremist ? "extremism" : "violence", null, null, 30, false);
        c = PoliticalShock(c, fatal ? 7 : injury ? 3 : .5);
        if (fatal || injury) vacancies.Add((c.Id, role, fatal));
        return c with
        {
            Bureau = b with
            {
                LastAttack = date,
                LastFatal = fatal ? date : b.LastFatal,
                Office = injury ? role : null,
                IncapacitatedUntil = injury ? LimitDate(date, 60) : null
            }
        };
    }

    internal WorldState OfficeIncident(WorldState world, string id, string role, bool fatal) =>
        For(world).ApplyOfficeIncident(world, id, role, fatal);

    private WorldState ApplyOfficeIncident(WorldState world, string id, string role, bool fatal)
    {
        var i = _countryIndex[id];
        var c = world.Countries[i];
        var player = world.PlayerStates?.Find(id);
        var date = world.Date;
        var g = c.Institutions!.Government!;
        var executive = role == "executive" || role == "crown" && g.Charter?.SovereignExecutive == true;
        if (role == "crown" && g.Crown is { } crown)
        {
            var health = fatal ? 0 : Math.Min(25, crown.Health);
            c = c with
            {
                Institutions = c.Institutions with
                {
                    Government = g with
                    { Crown = crown with { Health = health } }
                }
            };
            if (g.Charter?.Crown?.SharedHouse is { } house)
            {
                var countries = world.Countries.ToBuilder();
                foreach (var (index, peer) in world.Countries.Index())
                {
                    if (index == i || peer.Institutions?.Government is not { Crown: { } head } member ||
                        member.Charter?.Crown?.SharedHouse != house) continue;
                    countries[index] = peer with
                    {
                        Institutions = peer.Institutions with
                        {
                            Government = member with
                            { Crown = head with { Health = Math.Min(health, head.Health) } }
                        }
                    };
                }
                world = world with { Countries = countries.ToImmutable() };
            }
        }
        else if (role == "presidency" && fatal)
        {
            if (g.Indirect is { } indirect)
                g = g with { Indirect = indirect with { Acting = true, Since = date, Terms = 0, Next = LimitDate(date, 30) } };
            if (g.Presidency is { } president)
                g = g with { Presidency = president with { Acting = true, Since = date, Terms = 0, Next = LimitDate(date, 90) } };
            c = c with { Institutions = c.Institutions with { Government = g } };
        }
        else if (!executive && c.Politics is { } life)
        {
            if (role == "opposition" && life.Parties.Where(p => p.Admitted && p.Id != g.GoverningParty &&
                c.Assembly?.Cabinet?.Contains(p.Id) != true).MaxBy(p => p.Support) is { } party)
                life = life with
                {
                    Parties = life.Parties.Replace(party, party with
                    { Cohesion = Math.Max(0, party.Cohesion - (fatal ? 15 : 5)) })
                };
            else if (life.Ministers.FirstOrDefault(m => m.Office == role) is { } minister)
                life = life with
                {
                    Ministers = fatal ? life.Ministers.Remove(minister) :
                    life.Ministers.Replace(minister, minister with { Skill = Math.Max(0, minister.Skill - 5) })
                };
            c = c with { Politics = life };
        }
        if (fatal && (role == "presidency" || executive && g.Charter?.Executive == ExecutiveModel.Presidential) &&
            c.ExecutiveCycle is { Officeholder.Acting: false } cycle)
        {
            var departed = cycle.Officeholder.Name;
            c = c with
            {
                ExecutiveCycle = cycle with
                {
                    Officeholder = cycle.Officeholder with { Acting = true, Name = null, TermStarted = date, ConsecutiveTerms = 0 },
                    DeceasedOfficeholders = departed == null ? cycle.DeceasedOfficeholders :
                    [.. cycle.DeceasedOfficeholders ?? [], departed]
                }
            };
        }
        if (executive && fatal && role != "crown" && player?.InOffice != true)
        {
            if (!g.PermitsElections(c) && g.Committee == null)
                c = c with
                {
                    Institutions = c.Institutions with
                    {
                        Government = g with
                        {
                            OfficerAmbition = Math.Min(100, g.OfficerAmbition + 7),
                            Resilience = Math.Max(0, g.Resilience - 6)
                        }
                    }
                };
            c = FillVacancy(c, null, date).Country;
        }
        world = world with { Countries = world.Countries.SetItem(i, c) };
        if (player is not { Office: { } office }) return world;
        if (executive && player.InOffice)
        {
            if (fatal) return EndTenure(world, player, "deceased", role == "crown" ? "crown" : "death", null);
            var holder = office.Leader with
            {
                Status = "leave",
                Mandate = office.Leader.Mandate + 1,
                LeaveUntil = LimitDate(date, 60),
                Health = Math.Min(40, office.Leader.Health)
            };
            return ReplaceState(world, player with { Office = office with { Leader = holder } });
        }
        if (fatal && player.Seats is { } seats && seats.Any(s => s.Role == role))
            return ReplaceState(world, player with { Seats = seats.RemoveAll(s => s.Role == role) });
        return world;
    }
}
