namespace FactionColonies;

/* Tests for AutoResolveReinforcement: a caravan adding force to the defenders of an
   auto-resolving battle. Uses synthetic ops and forces; no game state. */
public static class AutoResolveReinforcementTests
{
    private static MilitaryOperation MakeOp(double defenderForce, double defenderEfficiency,
        BattleSubPhase subPhase = BattleSubPhase.Engaged, double attackerForce = 10)
    {
        var defender = new MilitaryForce
        {
            militaryLevel = defenderForce,
            militaryEfficiency = defenderEfficiency,
            forceRemaining = defenderForce
        };
        return new MilitaryOperation
        {
            phase = MilitaryOperationPhase.Engaged,
            defender = new MilitaryOperationParticipant { force = defender },
            battleResult = new BattleResult
            {
                attackerInitialForce = attackerForce,
                attackerForceRemaining = attackerForce,
                defenderInitialForce = defenderForce,
                defenderForceRemaining = defenderForce,
                defenderEfficiency = defenderEfficiency,
                subPhase = subPhase
            }
        };
    }

    [EmpireTest("Battle")]
    public static void AddDefenderForce_AppliesDefenderAdvantageOnce()
    {
        var op = MakeOp(6, 1.0);
        double expected = Math.Max(1, Math.Round(4 * FCSettings.defenderAdvantage));

        double added = AutoResolveReinforcement.AddDefenderForce(op, 4);

        TestAssert.AreEqual(expected, added, message: "Added force is raw force times the defender advantage");
        TestAssert.AreEqual(6 + expected, op.defender.force.forceRemaining, message: "Live defender force grows");
    }

    [EmpireTest("Battle")]
    public static void AddDefenderForce_KeepsBattleResultInStep()
    {
        var op = MakeOp(6, 1.0);

        double added = AutoResolveReinforcement.AddDefenderForce(op, 3);

        TestAssert.AreEqual(op.defender.force.forceRemaining, op.battleResult.defenderForceRemaining,
            message: "Result remaining force mirrors the live force");
        TestAssert.AreEqual(6 + added, op.battleResult.defenderInitialForce,
            message: "Initial force includes the reinforcement so casualty rates are measured against it");
    }

    [EmpireTest("Battle")]
    public static void AddDefenderForce_BlendsEfficiencyByForce()
    {
        var op = MakeOp(10, 2.0);

        double added = AutoResolveReinforcement.AddDefenderForce(op, 5);

        double expected = (10 * 2.0 + added * AutoResolveReinforcement.CaravanEfficiency) / (10 + added);
        TestAssert.AreEqual(expected, op.defender.force.militaryEfficiency,
            message: "Efficiency is the force-weighted average of defenders and caravan");
        TestAssert.AreEqual(expected, op.battleResult.defenderEfficiency,
            message: "Result efficiency matches the live force");
    }

    [EmpireTest("Battle")]
    public static void AddDefenderForce_NeverAddsLessThanOne()
    {
        var op = MakeOp(6, 1.0);

        double added = AutoResolveReinforcement.AddDefenderForce(op, 0);

        TestAssert.IsTrue(added >= 1, "Even a negligible caravan adds at least one force point");
    }

    [EmpireTest("Battle")]
    public static void CanReinforceDefender_LiveBattle_True()
    {
        TestAssert.IsTrue(AutoResolveReinforcement.CanReinforceDefender(MakeOp(6, 1.0)));
    }

    [EmpireTest("Battle")]
    public static void CanReinforceDefender_DefenderDepleted_False()
    {
        var op = MakeOp(6, 1.0);
        op.battleResult.defenderForceRemaining = 0;

        TestAssert.IsFalse(AutoResolveReinforcement.CanReinforceDefender(op),
            "A decided battle cannot be reinforced");
    }

    [EmpireTest("Battle")]
    public static void CanReinforceDefender_NotEngaged_False()
    {
        var op = MakeOp(6, 1.0);
        op.phase = MilitaryOperationPhase.Scheduled;

        TestAssert.IsFalse(AutoResolveReinforcement.CanReinforceDefender(op));
    }

    [EmpireTest("Battle")]
    public static void CanReinforceDefender_ManualBattle_False()
    {
        var op = MakeOp(6, 1.0);
        op.battleResult.wasManualBattle = true;

        TestAssert.IsFalse(AutoResolveReinforcement.CanReinforceDefender(op),
            "Manual battles take pawns on the map instead");
    }

    [EmpireTest("Battle")]
    public static void CanReinforceDefender_NoBattleResult_False()
    {
        var op = MakeOp(6, 1.0);
        op.battleResult = null;

        TestAssert.IsFalse(AutoResolveReinforcement.CanReinforceDefender(op));
        TestAssert.IsFalse(AutoResolveReinforcement.CanReinforceDefender(null));
    }

    [EmpireTest("Battle")]
    public static void TryReinforceDefender_NoFighters_ChangesNothing()
    {
        var op = MakeOp(6, 1.0);

        bool joined = AutoResolveReinforcement.TryReinforceDefender(op, new List<Pawn>(), out double added);

        TestAssert.IsFalse(joined);
        TestAssert.AreEqual(0.0, added);
        TestAssert.AreEqual(6.0, op.defender.force.forceRemaining, message: "Defender force is untouched");
    }

    [EmpireTest("Battle")]
    public static void ReinforcedDefender_LosesFewerRoundsOfAttrition()
    {
        // A reinforced force must survive at least as long as the original against the same attacker.
        var baseline = MakeOp(4, 1.0, attackerForce: 8);
        var reinforced = MakeOp(4, 1.0, attackerForce: 8);
        AutoResolveReinforcement.AddDefenderForce(reinforced, 4);

        var atk = new MilitaryForce { militaryLevel = 8, militaryEfficiency = 1.0, forceRemaining = 8 };
        double before = SimulateBattleFc.CalculateDefenderWinChance(atk, baseline.defender.force);
        double after = SimulateBattleFc.CalculateDefenderWinChance(atk, reinforced.defender.force);

        TestAssert.IsTrue(after >= before, "Added defender force must not lower the defender's win chance");
    }
}