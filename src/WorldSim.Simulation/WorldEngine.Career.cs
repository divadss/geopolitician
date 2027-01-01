using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Review the actual cabinet after the ordinary political calendar has
    // run. A change of status closes the old mandate before any order falls due.
    private WorldState ReviewCareer(WorldState world, PlayerState player)
    {
        var office = player.Office!;
        var leader = office.Leader;
        var id = player.Id;
        var index = _countryIndex[id];
        var country = world.Countries[index];
        var regime = country.Institutions?.Government;
        var status = world.Constitution?.Order?.Status(id);
        var date = world.Date;
        var monthly = date.Day == 2 && date > office.LastReview;
        var elected = country.Assembly is { Election: var poll, Provisional: false } && poll > leader.Since &&
            poll != leader.LastElection && poll <= date;
        var term = country.GovernmentTerm != leader.GovernmentTerm;
        var coup = regime?.LastCoup != null && regime.LastCoup != leader.LastCoup && regime.LastCoup >= leader.Since;
        var crown = regime?.Charter?.SovereignExecutive == true ? regime.Crown : null;
        var succession = leader.Acceded != null && (crown?.Acceded > leader.Acceded ||
            crown?.Regency is Regency.Disputed or Regency.Interregnum);
        var leaderChanged = regime?.Committee?.LeadershipSince > leader.Since;
        var absent = leader.Status == "leave";
        var ousted = status?.Lost == true || regime is { Authority: RegimeState.Occupation or RegimeState.Collapse } ||
            country.Institutions?.HasState != true;
        if (leader.Status != "deceased")
        {
            if (succession && (player.InOffice || absent))
                return EndTenure(world, player, "deceased", "crown", status?.Host);
            if ((player.InOffice || absent) && (ousted || coup))
                return EndTenure(world, player, "exile", coup ? "coup" : "occupation",
                    status?.Host ?? regime?.ExileHost ?? Sanctuary(player, world));
            if ((player.InOffice || absent) && regime != null)
            {
                if (leaderChanged || regime.Authority == RegimeState.Interim && regime.Since > leader.Since ||
                    (regime.Military && leader.Form != "junta") ||
                    !regime.Military && leader.Form == "junta" || regime.Charter?.Executive != PlayerAuthority.Model(player).Executive)
                    return EndTenure(world, player, "opposition", "transition", null);
                if (country.Assembly?.ConfidenceLostOn is { } lost && lost >= leader.Since)
                    return EndTenure(world, player, "opposition", "confidence", null);
            }

            var life = country.Politics;
            var winner = regime?.GoverningParty ?? (country.Assembly?.Cabinet is [var first, ..] ? first : null);
            var presidential = regime?.Charter?.Executive == ExecutiveModel.Presidential;
            if (presidential && regime?.Presidency?.Party != null) winner = regime.Presidency.Party;
            if (office.Party == null && life is { Parties.Length: > 0 } && regime?.PermitsElections(country) == true &&
                (player.InOffice || absent))
            {
                var faction = life.Parties.Where(p => p.Admitted).OrderByDescending(p => p.Support).FirstOrDefault();
                if (faction != null)
                {
                    var role = office.Terms[^1] with { Party = faction.Id };
                    office = office with { Party = faction.Id, Terms = office.Terms.SetItem(office.Terms.Length - 1, role) };
                }
            }

            if (term || elected)
            {
                var incumbent = !string.IsNullOrEmpty(office.Party) && winner == office.Party;
                var limit = player.Charter.Terms;
                if (player.InOffice || absent)
                {
                    if (term && (!incumbent || limit > 0 && leader.Elected >= limit) && crown == null)
                        return EndTenure(world, player with { Office = office }, "opposition",
                            incumbent ? "limit" : elected ? "election" : "dismissal", null);
                    if (term)
                    {
                        leader = leader with
                        {
                            GovernmentTerm = country.GovernmentTerm,
                            Mandate = leader.Mandate + 1,
                            Elected = leader.Elected + 1,
                            LastElection = country.Assembly?.Election
                        };
                        office = Minuted(office, new(date, "election", "retained", "mandate", "chamber", "citizens"));
                    }
                }
                else if (leader is { Status: "opposition", Campaigning: true } && incumbent && !ousted &&
                    (limit == 0 || leader.Elected < limit) && term)
                    return EnterOffice(world, player with { Office = office }, "election", false);

                leader = leader with { LastElection = country.Assembly?.Election, GovernmentTerm = country.GovernmentTerm };
            }
            // A liberated country can immediately return to partial or no
            // recognition. Its restored territorial title is dated even if
            // a monthly review has already updated its diplomatic status.
            if (leader is { Status: "exile", Cause: "occupation" or "displaced" } && !ousted &&
                status is { Lost: false, Host: null } && status.Since >= leader.Since && regime?.Suspended == false)
            {
                var reign = crown is { Regency: Regency.None } && leader.Acceded != null && crown.Acceded == leader.Acceded;
                var electedReturn = crown == null && winner == office.Party && winner != null &&
                    (player.Charter.Terms == 0 || leader.Elected <= player.Charter.Terms);
                if (leader.Cause == "occupation" && !coup && (reign || electedReturn))
                    return EnterOffice(world, player with { Office = office }, "restored", false);
                leader = leader with { Status = "opposition", Since = date, Host = null, Mandate = leader.Mandate + 1, Cause = "restored" };
                office = Minuted(office, new(date, "term", "opposition", "restored", "constitution", "cabinet"));
            }
            if (leader.Status == "opposition" && ousted)
                leader = leader with
                {
                    Status = "exile",
                    Since = date,
                    Host = status?.Host ?? Sanctuary(player, world),
                    Mandate = leader.Mandate + 1,
                    Campaigning = false,
                    Cause = "displaced"
                };
            if (monthly)
            {
                var age = leader.Age(date);
                var loss = .04 + .002 * Math.Max(0, age - 50) +
                    (country.Budget?.PaymentArrears > 0 ? .08 : 0);
                var draw = RandomEventCalendar.Sample(_scenario.EventSeed, date, "leader/health/" + leader.Generation, player.Id);
                var risk = .0015 * Math.Exp(Math.Max(0, age - 50) / 15);
                var health = Math.Clamp(leader.Health - loss + (absent ? 9 : 0) - (draw < risk ? 45 : 0), 0, 100);
                if (crown != null && (player.InOffice || absent)) health = crown.Health;
                var mortality = Math.Clamp(.00008 * Math.Exp((age - 40) / 10.4) + (health < 18 ? .09 : 0), 0, .35);
                if ((crown == null || !player.InOffice && !absent) && (health <= 0 || age > 111 ||
                    RandomEventCalendar.Sample(_scenario.EventSeed, date, "leader/death/" + leader.Generation, player.Id) < mortality))
                    return EndTenure(world, player, "deceased", "death", null);
                var reputation = player.Diplomacy?.Positions is { Length: > 0 } peers ?
                    100d * peers.Count(p => p.Recognition) / peers.Length : 40;
                var services = player.InOffice ? LanguageServices(player, country) : null;
                leader = leader with
                {
                    Popularity = Math.Clamp(.81 * leader.Popularity + .19 * (player.InOffice ?
                        country.GovernmentSupport + (services?.Reception ?? 0) : 100 - country.GovernmentSupport) +
                        (leader.Campaigning ? .5 : 0), 0, 100),
                    Standing = Math.Clamp(.9 * leader.Standing + .1 * reputation, 0, 100),
                    Health = health,
                    Capital = Math.Min(100, leader.Capital + (leader.Popularity > 55 ? 2 : 1))
                };
            }
            if (player.InOffice && (leader.Health < 45 || crown is { Regency: not Regency.None }))
            {
                leader = leader with { Status = "leave", Mandate = leader.Mandate + 1, LeaveUntil = LimitDate(date, 30) };
                office = Minuted(office, new(date, "leave", "acting", "illness", "constitution", "cabinet"));
            }
            else if (absent && leader.LeaveUntil <= date && leader.Health >= 52 && crown is not { Regency: not Regency.None })
            {
                leader = leader with { Status = "office", Mandate = leader.Mandate + 1, LeaveUntil = null };
                office = Minuted(office, new(date, "leave", "returned", "recovery", "constitution", "cabinet"));
            }
        }
        if (leader != office.Leader) office = office with { Leader = leader };
        if (ProgrammeCloseDue(office, date) || office.NextReview <= date || office.NextCommitment <= date)
            office = ReviewProgramme(world, player, office);
        if (monthly)
        {
            office = office with
            {
                LastReview = date,
                Interests = regime == null ? [] : PlayerAuthority.Groups(world, player, country, leader, office.Interests)
            };
        }
        return ReferenceEquals(office, player.Office) ? world : ReplaceState(world, player with { Office = office });
    }

    private string? Sanctuary(PlayerState state, WorldState world) => state.Diplomacy?.Positions
        .Where(p => p.Recognition && p.Country != state.Parent && world.Constitution?.Order?.Status(p.Country)?.Lost != true)
        .OrderByDescending(p => AccessModel.Affinity(_scenario, world, p.Country, state.Id))
        .ThenBy(p => p.Country, StringComparer.Ordinal).FirstOrDefault()?.Country;

    private WorldState EndTenure(WorldState world, PlayerState player, string status, string reason, string? host)
    {
        var office = player.Office!;
        var old = office.Leader;
        var index = _countryIndex[player.Id];
        var position = world.Countries[index];
        if (reason is "death" or "resignation" && old.Status is "office" or "leave")
        {
            var (successor, basis) = FillVacancy(position, office, world.Date);
            position = successor;
            world = world with { Countries = world.Countries.SetItem(index, position) };
            office = Minuted(office, new(world.Date, "succession", "acting", basis, "constitution", "cabinet"));
        }
        var terms = office.Terms;
        if (terms is [.., { Closing: null } current])
            terms = terms.SetItem(terms.Length - 1, current with { Departure = reason, Closing = MeasureOffice(world, player.Id) });
        var holder = old with
        {
            Status = status,
            Since = world.Date,
            LeaveUntil = null,
            LastElection = position.Assembly?.Election,
            Host = host,
            Cause = reason,
            Mandate = old.Mandate + 1,
            Campaigning = false,
            Health = status == "deceased" ? 0 : old.Health,
            Dead = status == "deceased" ? world.Date : null,
            LastCoup = position.Institutions?.Government?.LastCoup,
            GovernmentTerm = position.GovernmentTerm
        };
        office = Minuted(office with { Terms = terms, Leader = holder, IntelligenceDirected = false, IntelligenceStaff = 0, IntelligenceSpending = 0, IntelligenceSince = null },
            new(world.Date, "term", status, reason, "constitution", "cabinet"));
        // Public law and signed international obligations survive. An
        // unsigned motion cannot be carried by a former officeholder.
        foreach (var m in office.Agenda)
            if (m.Stage != "enacted")
                office = Minuted(office, MotionRecord(world.Date, m, "cancelled", "mandate"));
        office = office with
        {
            Agenda = [.. office.Agenda.Where(m => m.Stage == "enacted")],
            Agreement = null,
            Coalition = null,
            PlatformSigned = null
        };
        var notice = new WorldEvent($"{player.Id}/term/{holder.Mandate}", "leadership_change", world.Date,
            player.Id, null, player.Name + " · Změna ve vedení", reason switch
            {
                "death" or "crown" => "Pravomoci převzal ústavní nástupce.",
                "occupation" => "Vláda přesunula své působiště do exilu.",
                "coup" => "Dosavadní vedení ztratilo moc při převratu.",
                "election" => "Po hlasování převzala vládu nová většina.",
                "confidence" => "Vláda ztratila důvěru sněmovny.",
                _ => "Dosavadní vedení předalo pravomoci."
            }, player.PreviousEvent);
        return RecordState(world, world.PlayerStates!.Find(player.Id)!, player with { Office = office, PreviousEvent = notice.Id }, notice);
    }

    // The vacant office belongs to the constitution. A caretaker preserves
    // enacted laws and the treasury, and has no access to the former player's mandate.
    private static (CountryState Country, string Basis) FillVacancy(CountryState country, GovernmentOffice? office, DateOnly on)
    {
        if (country.Institutions?.Government is not { } regime || regime.Charter?.SovereignExecutive == true)
            return (country, "crown");
        var parliamentary = regime.Charter?.Executive is ExecutiveModel.Parliamentary or ExecutiveModel.Dual;
        var assembly = country.Assembly;
        var head = regime.Presidency;
        var elected = regime.PermitsElections(country);
        var next = country.NextElection;
        var urgent = LimitDate(on, 90);
        var authority = parliamentary ? "cabinet" : regime.Committee != null || regime.Military ? "council" : "deputy";
        if (parliamentary && assembly != null)
            assembly = assembly with { Caretaker = true, Confidence = null };
        if (elected && !parliamentary)
        {
            if (head != null) head = head with { Since = on, Acting = true, Terms = 0, Next = head.Next < urgent ? head.Next : urgent };
            else if (regime.Indirect is { } indirect)
                regime = regime with { Indirect = indirect with { Acting = true, Since = on, Next = LimitDate(on, 30), Terms = 0 } };
            else if (urgent < next) next = urgent;
        }
        if (!elected && office?.AppointedHeir is { } appointed)
        {
            var support = .4 * regime.ArmyLoyalty + .35 * regime.Resilience + .25 * office.Leader.Popularity;
            var backed = appointed == "family" ? support >= 62 : support >= 43;
            authority = backed ? appointed : "council";
            regime = regime with
            {
                Resilience = Math.Clamp(regime.Resilience + (backed ? 3 : -12), 0, 100),
                OfficerAmbition = Math.Clamp(regime.OfficerAmbition + (backed ? -3 : 8), 0, 100)
            };
        }
        return (country with
        {
            GovernmentTerm = country.GovernmentTerm + 1,
            NationalOffice = new(null, on),
            Assembly = assembly,
            NextElection = next,
            Institutions = country.Institutions with { Government = regime with { Presidency = head } }
        }, authority);
    }

    private WorldState EnterOffice(WorldState world, PlayerState player, string cause, bool nextGeneration)
    {
        var office = player.Office!;
        var leader = office.Leader;
        var country = world.Countries[_countryIndex[player.Id]];
        var regime = country.Institutions!.Government!;
        var throne = regime.Charter?.SovereignExecutive == true ? regime.Crown : null;
        var age = Math.Min(world.Date.Year - 1, throne?.Age ?? 39);
        var holder = leader with
        {
            Status = "office",
            Mandate = leader.Mandate + 1,
            Since = world.Date,
            GovernmentTerm = country.GovernmentTerm,
            Host = null,
            Cause = cause,
            Elected = nextGeneration ? 0 : cause == "restored" ? leader.Elected : leader.Elected + 1,
            Generation = leader.Generation + (nextGeneration ? 1 : 0),
            Born = nextGeneration ? world.Date.AddYears(-age) : leader.Born,
            Health = nextGeneration ? throne?.Health ?? 91 : leader.Health,
            Dead = null,
            LeaveUntil = null,
            LastCoup = regime.LastCoup,
            LastElection = country.Assembly?.Election,
            Acceded = throne?.Acceded,
            Capital = nextGeneration ? 20 : leader.Capital,
            Popularity = country.GovernmentSupport,
            Campaigning = false,
            Form = FoundingCatalog.Current(_scenario.Countries[_countryIndex[player.Id]], country.Institutions).Id
        };
        var facts = MeasureOffice(world, player.Id);
        var term = new LeadershipTerm(holder.Generation, holder.Form, office.Party, cause, facts);
        office = Minuted(office with
        {
            Leader = holder,
            AppointedHeir = null,
            Interests = PlayerAuthority.Groups(world, player, country, holder, []),
            Terms = office.Terms.Add(term),
            Checkpoint = facts
        }, new(world.Date, "term", "office", cause, "constitution", "cabinet"));
        return ReplaceState(world, player with { Office = office });
    }
}
