using WorldSim.Core;

namespace WorldSim.Server;

internal static partial class JournalViews
{
    // One catalogue for the section filter, the daily lead and the priority
    // of events on the map. A routine review cannot outrank a change of power.
    private static int GovernmentNews(string type) => type switch
    {
        "regime_transition" or "revolution" or "palace_coup" or "coup" or "state_collapse" or "civil_transfer" => 6,
        "constitutional_change" or "failed_coup" or "legislature_suspended" or "authority_suspended"
            or "government_lost_confidence" or "poll_annulled" => 5,
        "cabinet_dismissal" or "cabinet_resignation" or "political_crisis" or "legislature_replaced"
            or "royal_succession" or "head_of_state_succeeded" or "acting_president" or "authority_restored"
            or "constitutional_presidency" or "constitutional_poll" or "civil_conflict_phase" or "civil_accord"
            or "early_election_called" or "military_authority_changed" or "territorial_vote" => 4,
        "cabinet_censure" or "cabinet_formed" or "cabinet_formation_failed" or "civil_authority"
            or "confidence_withdrawn" or "emergency_review" or "executive_appointed" or "executive_delegations"
            or "executive_first_round" or "executive_inauguration" or "executive_repeat" or "head_of_state_term_started"
            or "leadership_council" or "legislature_convened" or "political_change" or "premier_formation_failed"
            or "premier_law_changed" or "premier_runoff" or "presidential_repoll" => 3,
        "regional_status" or "budget_decision" or "cabinet_nomination" or "candidate_review" or "confidence_agreement" or "legislature_confirmed"
            or "no_confidence_rejected" or "poll_confirmed" or "presidential_nomination" or "early_election_motion_rejected" => 2,
        "cabinet_review" or "national_priority" => 1,
        _ when type.Contains("reform", StringComparison.Ordinal) => 2,
        _ when type.Contains("election", StringComparison.Ordinal) => 3,
        _ => 0
    };

    internal static string Section(WorldEvent e) => e.Type switch
    {
        "NuclearAccident" or "PlantSafety" => "Society",
        "nuclear_programme_review" or "nuclear_programme_entry" or "PlantRestriction" => "Diplomacy",
        "nuclear_policy" or "nuclear_council" or "nuclear_breach" or "nuclear_accord" or "nuclear_treaty_changed"
            or "nuclear_diplomatic_response" => "Diplomacy",
        "nuclear_interception" or "nuclear_custody" or "nuclear_alert" or "ammunition_loss"
            or "depot_evacuated" or "depot_overrun" or "depot_transfer" or "depot_recovery" => "International",
        "joint_negotiation" or "regional_trade" or "bloc_change" or "mission_recalled" or "ceasefire-propose"
            or "ceasefire-accept" or "ceasefire-decline" or "ceasefire_effective" or "ceasefire_term_ended" => "Diplomacy",
        "frontier_pressure" or "border_incident" or "arms_delivery" => "International",
        "budget_shutdown" or "budget_enacted" or "budget_supplement" => "Economy",
        "opinion_crisis" or "opinion_crisis_closed" or "territorial_cession_effective" or "cooperation_forum" or "negotiation"
            or "strategic_interest" or "tariff_dispute" or "claim_challenged" or "agreement_disclosed" or "diplomatic_demand" => "Diplomacy",
        "air_raid" or "civil_damage_air" or "civil_damage_sea" or "strategic_crisis_report"
            or "intercontinental_missile_intercepted" or "intercontinental_missile_impact"
            or "fictional_nuclear_use" or "fictional_bombardment" or "nuclear_economic_shock"
            or "nuclear_crisis_report" or "nuclear_use" or "collective_defense" or "overseas_arrival" or "campaign_joined"
            or "overseas_contact" or "offshore_contact" or "intelligence_warning" => "International",
        "coalition_consultation" or "defense_requested" or "separate_armistice" or "defense_council" or "foreign_response" or "allied_refusal" or "defense_founded" or "defense_membership"
            or "defense_dissolved" or "peace_guarantee" or "guarantee_response" => "Diplomacy",
        "technology_milestone" => "Technology",
        "residential_migration" or "political_migration" or "historical_migration" or "faith_asylum"
            or "conflict_displacement" => "Migration",
        "DefenseAppropriation" or "prisoner_exchange" or "reserve_callup" or "personnel_released"
            or "personnel_located" or "naval_cruise" or "battle_resumed" => "Military",
        "crisis_consultations" or "mission_coalition" => "Diplomacy",
        "conflict_civilian_impacts" or "conflict_civilian_casualties" or "regional_incident" => "International",
        "terminal_route_shortfall" or "passenger_route_restriction" or "maritime_delay" => "Transport",
        "supply_crisis" or "harvest_weather_gain" or "harvest_weather_loss" or "aid_delivered"
            or "public_construction_started" or "labour_dispute" => "Economy",
        "Blackout" or "regional_energy_recovery" or "regional_energy_shortage" or "government_energy_response"
            or "energy_export_restricted" => "Energy",
        "war_protest" or "nuclear_demonstration" or "regional_unrest" or "regional_hazard" or "restoration_complete" or "disaster_damage" or "health_crisis"
            or "healthcare_connection_restricted" => "Society",
        "supply_chain" or "business_cycle" or "funding_squeeze" or "debt_distress" or "currency_float"
            or "financial_stress" or "fund_program" => "Economy",
        _ when GovernmentNews(e.Type) > 0 => "Government",
        _ when e.Type.StartsWith("army_", StringComparison.Ordinal) || e.Type.StartsWith("military_", StringComparison.Ordinal) => "Military",
        _ when e.Type.StartsWith("bank_", StringComparison.Ordinal) => "Economy",
        _ when e.Type.Contains("war_", StringComparison.Ordinal) || e.Type.Contains("peace", StringComparison.Ordinal) => "International",
        _ when e.Type.StartsWith("random_", StringComparison.Ordinal) || e.Type.StartsWith("living_costs_", StringComparison.Ordinal) => "Society",
        _ => "Other"
    };

    internal static int Priority(WorldEvent e) => Significance(e) switch
    {
        >= 5 => 4,
        4 => 3,
        3 or 2 => 2,
        _ => e.RegionId != null ? 1 : 0
    };

    private static int Significance(WorldEvent e) => e.Type switch
    {
        "war_opened" or "war_renewed" or "war_declared" or "war_started" or "peace_agreement" or "peace_signed" => 6,
        "nuclear_use" or "fictional_nuclear_use" or "nuclear_interception" or "nuclear_breach" => 6,
        "NuclearAccident" or "nuclear_programme_entry" => 5,
        "nuclear_programme_review" or "PlantRestriction" or "PlantSafety" => 4,
        "nuclear_crisis_report" or "strategic_crisis_report" or "nuclear_custody" or "depot_overrun" => 5,
        "nuclear_policy" or "nuclear_council" or "nuclear_accord" or "nuclear_treaty_changed" => 4,
        "nuclear_alert" or "ammunition_loss" or "depot_evacuated" or "depot_transfer" or "depot_recovery" => 3,
        "air_raid" or "civil_damage_air" or "civil_damage_sea" or "fictional_bombardment"
            or "intercontinental_missile_intercepted" or "intercontinental_missile_impact" or "nuclear_economic_shock" => 4,
        "collective_defense" or "defense_founded" or "defense_dissolved" or "campaign_joined" or "overseas_contact" => 5,
        "joint_negotiation" or "budget_shutdown" or "ceasefire_effective" or "frontier_pressure" => 4,
        "arms_delivery" or "mission_recalled" or "regional_trade" or "bloc_change" or "border_incident" => 3,
        "budget_enacted" or "budget_supplement" => 2,
        "war_entry" or "war_withdrawal" or "separate_armistice" or "defense_requested" => 4,
        "allied_refusal" or "defense_membership" or "defense_council" or "peace_guarantee" or "guarantee_response" => 4,
        "debt_distress" or "financial_stress" or "currency_float" => 5,
        "living_costs_confidence_crisis" or "technology_milestone" or "political_change" => 4,
        "cabinet_formed" or "cooperation_forum" or "fund_program" or "funding_squeeze" => 3,
        "territorial_cession_effective" => 5,
        "tariff_dispute" or "opinion_crisis" => 4,
        "opinion_crisis_closed" or "agreement_disclosed" or "claim_challenged" => 3,
        "regional_hazard" or "disaster_damage" => 3,
        "business_cycle" or "player_intervention" or "intelligence_warning" or "restoration_complete" => 2,
        "negotiation" or "coalition_consultation" => 1,
        _ when e.Type.Contains("peace", StringComparison.Ordinal) ||
            e.Type.Contains("war_", StringComparison.Ordinal) => 3,
        _ when e.Type.StartsWith("random_", StringComparison.Ordinal) || e.Type.StartsWith("living_costs_", StringComparison.Ordinal) => 2,
        "strategic_interest" or "supply_chain" => 1,
        _ => GovernmentNews(e.Type)
    };
}
