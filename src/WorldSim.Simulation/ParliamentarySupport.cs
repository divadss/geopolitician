using WorldSim.Core;

namespace WorldSim.Simulation;

// Confidence and supply are separate divisions. A deputy promising to
// abstain on censure can vote either way on the annual appropriation.
internal readonly record struct ParliamentarySupport(int Seats, int Loyal, int Tolerate,
    int BudgetSupport, int BudgetAbstain, int StatutoryVacancies = 0)
{
    internal int FundingVotes => Loyal + BudgetSupport;
    internal int CensureVotes => Seats - Loyal - Tolerate;

    internal static bool SupplyByVotesCast(ConstitutionalProcedure? rules, bool direct) =>
        direct || rules?.NegativeConfidence == true || rules?.Investiture is InvestitureRule.NoInitialVote or
            InvestitureRule.NoMajorityAgainst or InvestitureRule.Cast or InvestitureRule.Convention or InvestitureRule.SecondBallot;

    internal bool Funds(bool cast) => cast
        ? FundingVotes > Seats - FundingVotes - BudgetAbstain
        : 2 * FundingVotes > Seats + StatutoryVacancies;

    internal bool NeedsCensure(ConstitutionalProcedure? rules) =>
        rules?.Investiture is InvestitureRule.NoInitialVote or InvestitureRule.NoMajorityAgainst ||
        rules?.NegativeConfidence == true || Tolerate > 0;

    // A tie defeats a motion of no confidence. Under negative parliamentarism
    // abstentions count towards the denominator even when they are pivotal.
    internal bool Survives(ConstitutionalProcedure? rules) =>
        rules is { Investiture: InvestitureRule.NoInitialVote, NegativeConfidence: false }
            ? CensureVotes <= Loyal
            : 2 * CensureVotes <= Seats + StatutoryVacancies;
}
