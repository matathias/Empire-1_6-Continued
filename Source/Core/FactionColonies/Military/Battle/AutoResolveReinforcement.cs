namespace FactionColonies;

/// <summary>
/// Lets a player caravan that arrives at a settlement with an auto-resolving defense add its
/// colonists' strength to the defending force.
/// <para>An auto-resolved battle has no map: it is a series of d20 rounds between two
/// <see cref="MilitaryForce"/>s, and the only way to influence it is to change those forces. A
/// caravan therefore does not "join" in the spawn-on-the-map sense. Its fighters are converted to
/// force on the same cost-to-level curve squads use (<see cref="SquadPowerRegistry.LevelFromPawns"/>),
/// the defender advantage is applied to that force, and it is added to the live defender force.
/// The caravan's fighters are remembered on the op so they share in the casualties when the
/// battle resolves (see <see cref="BattleCasualtyApplicator.ApplyCasualtiesToPawns"/>).</para>
/// </summary>
public static class AutoResolveReinforcement
{
    /// <summary>Efficiency of a caravan's colonists. Their gear and skill are already priced into the
    /// level, so no efficiency bonus is layered on top.</summary>
    public const double CaravanEfficiency = 1.0;

    /// <summary>The caravan pawns that can fight: living, free, humanlike colonists who are not
    /// incapable of violence. Animals, prisoners and slaves ride along but do not fight.</summary>
    public static List<Pawn> EligibleFighters(IEnumerable<Pawn> pawns)
    {
        List<Pawn> fighters = [];
        if (pawns is null) return fighters;
        foreach (Pawn pawn in pawns)
        {
            if (pawn is null || pawn.Dead || pawn.Destroyed) continue;
            if (!pawn.IsColonist) continue;
            if (pawn.WorkTagIsDisabled(WorkTags.Violent)) continue;
            fighters.Add(pawn);
        }
        return fighters;
    }

    /// <summary>The raw (pre-defender-advantage) force <paramref name="fighters"/> contribute: their
    /// effectiveness-weighted gear and body value mapped to a military level, rounded to whole force
    /// points the way <see cref="MilitaryForce"/> does, never below 1.</summary>
    public static double ForceFromFighters(IEnumerable<Pawn> fighters)
    {
        return Math.Max(1, Math.Round(SquadPowerRegistry.LevelFromPawns(fighters)));
    }

    /// <summary>True while <paramref name="op"/> is a live auto-resolve battle that can still be
    /// reinforced: engaged, rolling rounds, and not yet decided.</summary>
    public static bool CanReinforceDefender(MilitaryOperation op)
    {
        return op is not null
               && op.phase == MilitaryOperationPhase.Engaged
               && op.defender?.force is not null
               && op.battleResult is { wasManualBattle: false, IsComplete: false };
    }

    /// <summary>Adds the force of <paramref name="fighters"/> not already fighting for
    /// <paramref name="op"/> to its defenders. Returns false (changing nothing) when the battle can no
    /// longer be reinforced or every fighter has already joined.</summary>
    /// <param name="addedForce">Force points actually added to the defenders, defender advantage
    /// included.</param>
    public static bool TryReinforceDefender(MilitaryOperation op, IReadOnlyList<Pawn> fighters,
        out double addedForce)
    {
        addedForce = 0;
        if (!CanReinforceDefender(op) || fighters is null) return false;

        List<Pawn> fresh = [];
        foreach (Pawn pawn in fighters)
        {
            if (pawn is not null && !op.caravanDefenders.Contains(pawn)) fresh.Add(pawn);
        }
        if (fresh.Count == 0) return false;

        addedForce = AddDefenderForce(op, ForceFromFighters(fresh));
        op.caravanDefenders.AddRange(fresh);
        return true;
    }

    /// <summary>Adds <paramref name="rawForce"/> to the live defender force of <paramref name="op"/>.
    /// The defender advantage is applied once, like it is to the original defenders; the defender's
    /// efficiency becomes the force-weighted blend of the existing defenders and the caravan; and the
    /// in-flight <see cref="BattleResult"/> counters move with it so the round log, casualty rate and
    /// victory detection all see the reinforced force. Returns the force points added.</summary>
    public static double AddDefenderForce(MilitaryOperation op, double rawForce)
    {
        MilitaryForce defender = op.defender.force;
        BattleResult result = op.battleResult;

        double added = Math.Max(1, Math.Round(rawForce * FCSettings.defenderAdvantage));
        double existing = Math.Max(0, defender.forceRemaining);

        defender.militaryEfficiency =
            (existing * defender.militaryEfficiency + added * CaravanEfficiency) / (existing + added);
        defender.militaryLevel += rawForce;
        defender.forceRemaining += added;

        result.defenderForceRemaining += added;
        result.defenderInitialForce += added;
        result.defenderEfficiency = defender.militaryEfficiency;
        return added;
    }
}
