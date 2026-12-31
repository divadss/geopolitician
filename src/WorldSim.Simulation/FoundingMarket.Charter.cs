using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class FoundingMarket
{
    private bool CanRotate()
    {
        if (_federalPartner == null) return false;
        var partner = _world.Countries.First(c => c.Id == _federalPartner);
        return (partner.Institutions?.Government?.Charter ??
            _scenario.Countries.First(c => c.Id == partner.Id).Charter)?.Crown != null;
    }

    private StateCharter DefaultCharter(GovernmentForm model) => new(
        Structure: model.Id == "rotating" ? "federal" : "unitary",
        Chambers: model.Id is "personal" or "absolute" or "junta" ? 0 : 1,
        Terms: model.Id is "president" or "assembly" ? 2 : 0,
        Succession: model.Crown == "hereditary" ? "equal" : model.Crown,
        Ballots: model.Id == "directory" ? "binding" : "consultative",
        Religion: model.Id == "clerics" ? "established" : "secular", Capital: _places.FirstOrDefault());

    private void ValidateCharter(GovernmentForm model, StateCharter charter)
    {
        if (charter.Structure is not ("unitary" or "federal" or "confederation") ||
            charter.Chambers is < 0 or > 2 || charter.Years is < 4 or > 6 || charter.Terms is < 0 or > 2 ||
            charter.Assent is not ("formal" or "return" or "qualified" or "court") ||
            charter.Assent == "qualified" && !HoldsVeto(model) ||
            charter.Autonomy is not ("central" or "municipal" or "regional") ||
            charter.Ballots is not ("consultative" or "binding" or "none") ||
            charter.Economy is not ("market" or "social" or "mixed" or "state" or "planned") ||
            charter.Money is not ("retain" or "union" or "own") ||
            charter.Languages is not ("retain" or "single" or "multiple") ||
            charter.Religion is not ("secular" or "established") ||
            charter.Denomination != null && (charter.Religion != "established" ||
                !Beliefs.Eligible(charter.Denomination)) ||
            charter.Alignment is not ("open" or "neutral" or "alliance" or "integration") ||
            charter.Service is not ("voluntary" or "compulsory" or "mixed"))
            throw new InvalidOperationException("Neplatná volba v zakládací listině.");
        if (charter.Capital == null ? !_places.IsEmpty : !_places.Contains(charter.Capital))
            throw new InvalidOperationException("Sídlo vlády musí ležet ve vybraném regionu.");
        if (charter.Structure != "unitary" && (_federalPartner == null || charter.Autonomy == "central"))
            throw new InvalidOperationException("Federace a konfederace potřebují souhlas druhého člena a vlastní samosprávu.");
        if (model.Id == "rotating" && (charter.Structure != "federal" || !CanRotate()))
            throw new InvalidOperationException("Rotace koruny vyžaduje federaci monarchií.");
        if (model.Id == "clerics" && charter.Religion != "established")
            throw new InvalidOperationException("Duchovní rada vyžaduje státní náboženství.");
        if (model.Crown == "hereditary" ? charter.Succession is not ("equal" or "malePreference" or "maleLine") :
            charter.Succession != model.Crown)
            throw new InvalidOperationException("Pravidlo nástupnictví neodpovídá zvolené formě vlády.");
        if (model.Id is "personal" or "absolute" or "junta" ? charter.Chambers > 1 || charter.Terms > 0 :
            charter.Chambers == 0)
            throw new InvalidOperationException("Uspořádání parlamentu neodpovídá zvolené formě vlády.");
        if (charter.Terms != 0 && model.Executive == ExecutiveModel.Royal)
            throw new InvalidOperationException("O předání koruny rozhoduje nástupnický zákon.");
        if ((model.Crown != "" && model.Executive == ExecutiveModel.Parliamentary ||
            model.Id is "personal" or "absolute" or "junta" or "clerics" or "directory") && charter.Assent != "formal")
            throw new InvalidOperationException("Tato forma vlády nepřipouští samostatné veto hlavy státu.");
    }

    internal static ConstitutionalRules Law(GovernmentForm model, StateCharter charter, DateOnly date, int age = 44)
    {
        CrownLaw? crown = model.Crown.Length == 0 ? null : new(charter.Succession switch
        {
            "maleLine" => SuccessionLaw.MaleLine,
            "malePreference" => SuccessionLaw.MalePreference,
            "family" => SuccessionLaw.FamilyCouncil,
            "elective" or "rotation" => SuccessionLaw.Elective,
            _ => SuccessionLaw.Equal
        }, age, HeirAge: model.Crown == "hereditary" ? Math.Max(0, age - 26) : null,
            TermYears: model.Crown == "rotation" ? 5 : 0, Rotating: model.Crown == "rotation", Acceded: date);
        var structure = charter.Structure switch
        {
            "federal" => StateStructure.Federal,
            "confederation" => StateStructure.Confederation,
            _ => charter.Autonomy == "regional" ? StateStructure.Devolved : StateStructure.Unitary
        };
        var assent = charter.Assent switch
        {
            "return" => AssentRule.Return,
            "qualified" => AssentRule.TwoThirds,
            "court" => AssentRule.Judicial,
            _ => AssentRule.Formal
        };
        return new(model.Executive, model.Head, model.HeadPower, structure, crown,
            Rights: new(model.Competition, model.Checks, model.Liberties))
        {
            Articles = new(Assent: assent, IndirectYears: charter.Years,
                Deployment: model.Powers.War == Power.Decide ? WarApproval.Executive :
                    model.Executive == ExecutiveModel.Council ? WarApproval.Council : WarApproval.Prior),
            Neutrality = charter.Alignment == "neutral" ? NeutralityRule.Qualified : NeutralityRule.None,
            Representation = new(Upper: charter.Chambers == 2 ? 30 : 0, IndirectLimit: charter.Terms),
            Civic = charter.Ballots == "binding" ? new(MandatoryCharter: true, Quorum: .5) : null
        };
    }

    public StateQuote Quote(StateDraft draft, int version, IEnumerable<string>? otherNames = null)
    {
        if (Offer.Obstacle != null) throw new InvalidOperationException(Offer.Obstacle);
        if (draft == null || draft.Parent != Offer.Parent || draft.Region != Offer.Region)
            throw new InvalidOperationException("Správa regionu se změnila. Obnovte nabídku.");
        var form = Offer.Forms.FirstOrDefault(f => f.Model.Id == draft.Form) ??
            throw new InvalidOperationException("Neznámá forma vlády.");
        if (form.Obstacle != null) throw new InvalidOperationException(form.Obstacle);
        var route = Offer.Routes.FirstOrDefault(r => r.Id == draft.Route) ??
            throw new InvalidOperationException("Pro vybrané území není tato událost dostupná.");
        var path = form.Paths.FirstOrDefault(p => p.Id == draft.Route) ??
            throw new InvalidOperationException("Tato událost nevede ke zvolené formě vlády. Vyberte jinou událost.");
        if (route.Obstacle != null) throw new InvalidOperationException(route.Obstacle);

        var names = _scenario.Countries.SelectMany(c => new[] { c.Id, c.Name })
            .Concat((_world.PlayerStates?.States ?? []).Where(p => p.Status != "Cancelled").Select(p => p.Name))
            .Concat((_world.Constitution?.Order?.Governments ?? []).Select(g => g.Name))
            .Concat((_world.Constitution?.Federations ?? []).Select(f => f.Name))
            .Concat(otherNames ?? []);
        var name = StateIdentity.Name(draft.Name, names);
        var flag = StateIdentity.Flag(draft.Flag);
        if (!_held.IsEmpty)
        {
            var nameKey = StateIdentity.Key(name);
            if (_held.Any(x => x.NameKey == nameKey))
                throw new InvalidOperationException("Název se příliš podobá existujícímu nebo vyhrazenému názvu.");
        }
        if (_world.PlayerStates?.States.Any(s => s.Status != "Cancelled" && s.Flag == flag) == true ||
            _held.Any(x => x.Symbol == flag.Symbol))
            throw new InvalidOperationException("Tuto vlajku už používá jiný stát.");
        var charter = draft.Charter ?? form.Defaults;
        if (draft.Policy != null) PlayerAuthority.Validate(draft.Policy);
        ValidateCharter(form.Model, charter);
        var risk = path.Risk;
        var partner = charter.Structure == "unitary" ? null : _federalPartner;
        var compensation = route.Id == "buyout" ? _compensation : 0;
        var key = FormattableString.Invariant($"{Offer.Settlement}/{route.Id}/{form.Model.Id}/{risk}/{route.Partner}/{partner}/{Offer.Currency}/{compensation:R}/{ArticlesKey(charter)}");
        var extra = form.Articles.Sum(a => a.Applies(charter) ? a.Premium : 0);
        var total = checked(form.Premium + extra);
        return new(draft with { Name = name, Flag = flag, Charter = charter }, _price.Credits, route.Premium, total,
            checked(_price.Credits + route.Premium + total), Offer.Effective, key, form.Model.Role, risk, route.Partner,
            compensation, version, extra);
    }

    public WorldState Reserve(FoundingOrder order, string id, IEnumerable<string>? aliases = null)
    {
        var offer = Quote(order.Draft, order.Version, aliases);
        // A fast clock can move the next valid date during review. A rolling
        // date is opt-in and never changes the signed costs or partner.
        if (order.Draft != offer.Draft || order.Settlement != offer.Settlement ||
            order.Effective != offer.Effective && (!order.FlexibleDate || order.Effective > offer.Effective ||
                order.Effective.Day != 2 || order.Effective < FoundingCatalog.EffectiveOn(_scenario.Start)) ||
            order.Credits != offer.Credits || string.IsNullOrEmpty(id) || _world.Countries.Any(c => c.Id == id) ||
            _world.PlayerStates?.Find(id) != null)
            throw new InvalidOperationException("Podmínky se změnily. Zkontrolujte nabídku znovu.");
        var route = FoundingCatalog.Routes.First(r => r.Id == order.Draft.Route);
        var state = Ratify(offer, id);
        var reaction = FoundingReactions.Describe(state.Story!.Local!);
        var opening = new WorldEvent(id + "/opening", "state_preparation", _world.Date, _parent.Id, _region.Id,
            $"{_region.Name} · {route.Name}", $"{route.Opening} {reaction}", null);
        state = state with { PreviousEvent = opening.Id };
        return _world with
        {
            Revision = _world.Revision + 1,
            Events = [opening],
            PlayerStates = new([.. _world.PlayerStates?.States ?? [], state]) { Proposals = _world.PlayerStates?.Proposals }
        };
    }

    internal PlayerState Ratify(StateQuote quote, string id)
    {
        var draft = quote.Draft;
        var model = Offer.Forms.First(f => f.Model.Id == draft.Form).Model;
        var terms = new FoundingMandateTerms(Offer.Support, Offer.Turnout, quote.Partner, Offer.Share, quote.Compensation,
            draft.Route == "coup" ? _volunteers : 0, quote.Risk, Offer.Capital, Offer.Isolated, _price.Port);
        return new(id, draft.Parent, draft.Region, draft.Name, draft.Flag, draft.Route, model.Id, draft.Charter!,
            Offer.Date, Offer.Effective, terms)
        {
            SignedRules = Law(model, draft.Charter!, quote.Effective),
            Story = new(FoundingReactions.Local(_country, draft, model, Offer.Date, _parent))
            {
                Appointment = FoundingCatalog.ForGovernment(model.Id).Appointment
            },
            Instructions = draft.Policy,
            FederalPartner = draft.Charter!.Structure == "unitary" ? null : Offer.FederalPartner
        };
    }
}
