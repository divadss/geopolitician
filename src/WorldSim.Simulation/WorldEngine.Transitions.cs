using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState ReviewTransition(WorldState world, PlayerState player)
    {
        var change = player.Transition!;
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var date = world.Date;
        if (country.GovernmentTerm != change.Term || country.Institutions?.Government is not { } government ||
            GovernmentMarket.Model(world, country, _scenario.Countries[index])?.Id != change.To)
            return ReplaceState(world, player with { Transition = change with { Reviews = 3 } });
        var elapsed = date.DayNumber - change.On.DayNumber;
        if (elapsed < (change.Reviews switch { 0 => 7, 1 => 30, _ => 90 })) return world;
        var from = FoundingCatalog.Forms.First(f => f.Id == change.From);
        var to = FoundingCatalog.Forms.First(f => f.Id == change.To);
        var risk = NationalTransition.Pressure(country, change.Route, to.Distance(from));
        change = change with { Reviews = change.Reviews + 1 };
        if (RandomEventCalendar.Sample(_scenario.EventSeed, date, "transition", player.Id) >= risk)
            return ReplaceState(world, player with { Transition = change });

        var unrest = government.Protest + 100 - country.GovernmentSupport;
        var military = world.Security?.Defense.Any(f => f.CountryId == player.Id && f.ActivePersonnel > 0) == true;
        var split = military && (government.ArmyLoyalty < 45 || change.Route == "coup");
        var strike = !split && unrest > 70 && (country.PublicAffairs is { Unions.Length: > 0 }
            ? IndustrialRelations.General(country) : country.Development?.Observation.Employment > 0);
        var incident = split ? "armySplit" : strike ? "generalStrike" : "protests";
        var description = split ? "Část důstojníků odmítla podpořit novou vládu. Loajalita armády poklesla." :
            strike ? "Nespokojenost se změnou režimu vyústila ve stávku. Vláda ztratila podporu a protesty zesílily." :
            "Demonstrace proti ústavní změně oslabily podporu vlády a její vyjednávací pozici.";
        var notice = new WorldEvent(change.EventId + "/reaction", "constitutional_crisis", date, player.Id, null,
            split ? "Rozkol ve velení armády" : strike ? "Generální stávka" : "Protesty proti vládě",
            description, change.EventId);
        government = government with
        {
            ArmyLoyalty = Math.Max(0, government.ArmyLoyalty - (split ? 22 : 0)),
            OfficerAmbition = Math.Min(100, government.OfficerAmbition + (split ? 16 : 0)),
            Protest = Math.Min(100, government.Protest + (split ? 6 : 20)),
            StrikeMonths = strike ? Math.Max(1, government.StrikeMonths) : government.StrikeMonths
        };
        country = country with
        {
            GovernmentSupport = Math.Max(0, country.GovernmentSupport - (strike ? 14 : 8)),
            Institutions = country.Institutions with { Government = government }
        };
        var office = player.Office!;
        return ReplaceState(world with
        {
            Countries = world.Countries.SetItem(index, country),
            Events = world.Events.Add(notice)
        }, player with
        {
            Transition = change with { Incident = incident, IncidentOn = date },
            PreviousEvent = notice.Id,
            Office = Minuted(office with { Leader = office.Leader with { Capital = Math.Max(0, office.Leader.Capital - 10) } },
                new(date, "reform", "crisis", incident, "constitution", "cabinet"))
        });
    }
}
