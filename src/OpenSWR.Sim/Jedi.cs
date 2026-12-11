using static OpenSWR.Sim.GameMath;

namespace OpenSWR.Sim;

/// <summary>
/// Force fields and their hooks, the Force-rank roll, Jedi training (the Jedi training mission), Force duels (pairing
/// and resolution), Force growth outside Dagobah and the discovery of Force users (Force discovery timer).
/// Not modelled: UI messages.
/// </summary>
public static class Jedi
{
    // Force fields.

    /// <summary>Highest value of the Force rank and Force training fields: their setters clamp to it.</summary>
    const int MaxForceField = 32767;

    /// <summary>
    /// ForceRank setter (clamped, on change). Its hook recomputes Force (rank + training), then runs the Force hook on
    /// change.
    /// </summary>
    public static void SetForceRank(GameState game, Character c, int value)
    {
        value = Math.Clamp(value, 0, MaxForceField);
        if (value == c.ForceRank)
        {
            return;
        }

        int old = c.Force;
        c.ForceRank = value;
        if (c.Force != old)
        {
            Changed(game, c, old);
        }
    }

    /// <summary>
    /// ForceTraining setter (clamped, on change). Its hook recomputes Force, then runs the Force hook on change.
    /// </summary>
    public static void SetForceTraining(GameState game, Character c, int value)
    {
        value = Math.Clamp(value, 0, MaxForceField);
        if (value == c.ForceBonus)
        {
            return;
        }

        int old = c.Force;
        c.ForceBonus = value;
        if (c.Force != old)
        {
            Changed(game, c, old);
        }
    }

    /// <summary>
    /// Force changed: UI StoryPostKind.ForceChanged (old, new) from the character's live views, then the Force hook.
    /// </summary>
    static void Changed(GameState game, Character c, int old)
    {
        game.StoryPost(StoryPostKind.ForceChanged, c, old, c.Force);
        ForceHook(game, c);
    }

    /// <summary>
    /// Force hook, only for a new Force != 0: the enhanced skills (computed on read), FastHeal, DiscoveringForceUser
    /// (Force discovery timer). For Luke, then his FinalBattleReady recompute. No draw.
    /// </summary>
    static void ForceHook(GameState game, Character c)
    {
        if (c.Force != 0)
        {
            Prisoners.ForceChanged(game, c);
            TimerCatalogue.RecomputeForceActive(game, c);
        }
        if (c.Ref == Refs.Luke)
        {
            Story.RecomputeLukeReady(game, c);
        }
    }

    /// <summary>ForceAware setter. Its hook runs the Force-rank roll on change.</summary>
    public static void SetForceAware(GameState game, Character c)
    {
        if (c.KnownJedi)
        {
            return;
        }

        c.KnownJedi = true;
        RankRoll(game, c);
    }

    /// <summary>
    /// Force-rank roll: when ForceRank = 0 and ForcePotential and ForceAware, ForceRank := JediLevel base +
    /// roll(JediLevel variance).
    /// </summary>
    static void RankRoll(GameState game, Character c)
    {
        if (c.ForceRank != 0 || !c.JediPotential || !c.KnownJedi)
        {
            return;
        }

        Skill level = c.Definition.JediLevel;
        SetForceRank(game, c, (int)level.Base + game.Random.Roll((int)level.Variance, DrawSite.ForceRank));
    }

    // Jedi training.

    /// <summary>A resolving character: a registry lookup with a parent; Destroyed is not tested.</summary>
    static bool Resolves(Character? c) => c is { Container: not null };

    /// <summary>
    /// Teacher rule: the first Team character [48, 60) that resolves, has IsJediTrainer and
    /// Force >= JediTeacherMinForce.
    /// </summary>
    static Character? FindTeacher(GameState game, Mission m) =>
        m.Team.OfType<Character>()
            .FirstOrDefault(c => Resolves(c) && c.Definition.IsJediTrainer != 0
                && c.Force >= game.Rules.JediTeacherMinForce);

    /// <summary>
    /// Phase hook, after the standard one: entering phase 2, teacher := the rule's character if one is found (else
    /// unchanged).
    /// </summary>
    internal static void TrainingPhase(GameState game, Mission m, int phase)
    {
        if (phase == MissionPhase.LeaderSelection && FindTeacher(game, m) is { } t)
        {
            m.Teacher = t;
        }
    }

    /// <summary>
    /// Probability: Force(teacher) - Force(student) for a character with a resolving teacher, else 0 (the teacher
    /// itself: 0).
    /// </summary>
    internal static int Probability(Mission m, Agent a) =>
        a is Character s && Resolves(m.Teacher) && m.Teacher != s ? m.Teacher!.Force - s.Force : 0;

    /// <summary>
    /// Attempt, for every collected member, never stops: chance(p); on success for a character with a resolving
    /// teacher: f' = Fs if Fs >= Ft, else Fs + roll(pct(Ft - Fs, JediTrainingForcePercent)); f' != Fs gives
    /// ForceTraining += f' - Fs, TaskStatus := 3.
    /// </summary>
    internal static void Attempt(GameState game, Mission m, Agent a, int p)
    {
        if (!game.Random.Chance(p, DrawSite.JediTraining) || a is not Character s || !Resolves(m.Teacher))
        {
            return;
        }

        int studentForce = s.Force;
        int teacherForce = m.Teacher!.Force;
        int trained = studentForce >= teacherForce ? studentForce
            : studentForce + game.Random.Roll(Pct(teacherForce - studentForce, game.Rules.JediTrainingForcePercent),
                DrawSite.JediGain);
        if (trained == studentForce)
        {
            return;
        }

        SetForceTraining(game, s, s.ForceBonus + trained - studentForce);
        m.TaskStatus = MissionTaskStatus.Succeeded;
    }

    /// <summary>
    /// Leave, after the standard leave: when the teacher left a running mission, CompletionStatus is 11.
    /// </summary>
    internal static void Left(GameState game, Mission m, Agent a)
    {
        if (m.Kind == MissionKind.JediTraining && m.Teacher == a && m.CompletionStatus == MissionCompletion.None)
        {
            Missions.SetCompletion(game, m, MissionCompletion.TeacherLeft);
        }
    }

    /// <summary>
    /// System Bombard (status 9) / Assault (status 10) set (the 1 to 0 posts have no effect): every Usable
    /// Jedi-training mission (key order) whose TargetLocationKey is the system and whose Phase &gt; 6, while
    /// CompletionStatus = 0, gets the status.
    /// </summary>
    internal static void Abort(GameState game, StarSystem s, MissionCompletion status)
    {
        foreach (Mission m in game.Missions.Where(m => m.Usable && m.Kind == MissionKind.JediTraining
            && m.TargetLocation == s && m.Phase > MissionPhase.Arrived).OrderBy(m => m.Key).ToList())
        {
            if (m.CompletionStatus == MissionCompletion.None)
            {
                Missions.SetCompletion(game, m, status);
            }
        }
    }

    // Duels.

    /// <summary>
    /// Pairing, after a successful Force detection of member b by opponent a: only if both EncounterKeys are none:
    /// one command serial; knowledge mode Commanders of b's location for both sides; the keys point at each other, both
    /// encounter serials := it.
    /// </summary>
    internal static void Pair(GameState game, Character b, Character a)
    {
        if (b.EncounterKey is not null || a.EncounterKey is not null)
        {
            return;
        }

        uint serial = game.Clock.NextSerial();
        Knowledge.UpdateAt(game, b, KnowledgeMode.Commanders, Owner.Alliance, Owner.Empire);
        (b.EncounterKey, a.EncounterKey, b.EncounterSerial, a.EncounterSerial) = (a, b, serial, serial);
        // UI encounter sets: the pairing starts a new context, so both posts form one group (Inferred).
        game.StoryGroup = game.NextStoryGroup();
        game.StoryPost(StoryPostKind.ForceEncounter, b, 0, 1, a);
        game.StoryPost(StoryPostKind.ForceEncounter, a, 0, 1, b);
        game.StoryGroup = 0;
    }


    /// <summary>
    /// Duel, only for a mutual pair with equal nonzero serials: 1. evasion of A chance(T(RLEVADTB, EnhCombat(A) -
    /// EnhCombat(B))): success is an evasion, failure a capture (captor B); dA = A's Injury gain. 2.-4. wounds: on A
    /// only if dA = 0, q = max(DuelWoundMinChance, eB - eA); on B always, q = max(DuelWoundMinChance, eA - eB). 5. base
    /// Combat += DuelCombatGain for A if dB != 0, for B if dA != 0. 6. keys and serials cleared. 7. Force growth by
    /// role.
    /// </summary>
    internal static void Duel(GameState game, Character a, Character b)
    {
        if (a.EncounterKey != b || b.EncounterKey != a || a.EncounterSerial == 0
            || a.EncounterSerial != b.EncounterSerial)
        {
            return;
        }

        RuleSettings g = game.Rules;
        int Combat(Character c) => Missions.Enhanced(game, c, SkillIndex.Combat);
        int before = a.Injury;
        if (game.Random.Chance(Missions.Table(game, "RLEVADTB", Combat(a) - Combat(b)) ?? 0, DrawSite.EncounterCheck))
        {
            Missions.Evaded(game, a);
        }
        else
        {
            Prisoners.Capture(game, a, b);
        }

        int woundA = a.Injury - before;
        int combatB = Combat(b);
        int combatA = Combat(a);
        if (woundA == 0)
        {
            woundA = Wound(game, a, combatB - combatA);
        }

        int woundB = Wound(game, b, combatA - combatB);
        if (woundB != 0)
        {
            a.Skills[SkillIndex.Combat] += g.DuelCombatGain;
        }

        if (woundA != 0)
        {
            b.Skills[SkillIndex.Combat] += g.DuelCombatGain;
        }

        (a.EncounterKey, b.EncounterKey, a.EncounterSerial, b.EncounterSerial) = (null, null, 0, 0);
        // UI encounter clears and Luke's heritage post form the resolution's group (Inferred context).
        game.StoryGroup = game.NextStoryGroup();
        game.StoryPost(StoryPostKind.ForceEncounter, a, 1, 0);
        game.StoryPost(StoryPostKind.ForceEncounter, b, 1, 0);
        Growth(game, a, b);
        game.StoryGroup = 0;
    }

    /// <summary>
    /// Duel wound: chance = max(DuelWoundMinChance, advantage), chance(chance); success gives wound = roll(chance) +
    /// roll(DuelWoundRoll) + DuelWoundAdd, and the character takes that wound.
    /// </summary>
    static int Wound(GameState game, Character c, int advantage)
    {
        RuleSettings g = game.Rules;
        int chance = Math.Max(g.DuelWoundMinChance, advantage);
        if (!game.Random.Chance(chance, DrawSite.DuelWound))
        {
            return 0;
        }

        int wound = game.Random.Roll(chance, DrawSite.DuelWound)
            + game.Random.Roll(g.DuelWoundRoll, DrawSite.DuelWound) + g.DuelWoundAdd;
        Missions.ApplyWound(game, c, wound);
        return wound;
    }

    /// <summary>
    /// Step 7: Luke with Vader (KnowsHeritage; heritage wound roll(HeritageWoundRoll) + HeritageWoundAdd while not
    /// Captured and Force &lt; HeritageWoundMaxForce; rank + max(LukeVaderForceMinGain, pct(delta F,
    /// LukeVaderForcePercent))), Luke with Palpatine (LukePalpatineForceMinGain, LukePalpatineForcePercent), Leia
    /// (ForceAware) with Vader (LeiaVaderForceMinGain, LeiaVaderForcePercent) or Palpatine (LeiaPalpatineForceMinGain,
    /// LeiaPalpatineForcePercent); gains only while not Captured; the pct term only for delta F &gt; 0. A pair counts
    /// with either character as A or B.
    /// </summary>
    static void Growth(GameState game, Character a, Character b)
    {
        RuleSettings g = game.Rules;
        Character? Who(uint r) => a.Ref == r ? a : b.Ref == r ? b : null;
        (Character? luke, Character? leia, Character? vader, Character? pal) =
            (Who(Refs.Luke), Who(Refs.Leia), Who(Refs.Vader), Who(Refs.Palpatine));
        void Gain(Character c, Character other, int min, int pct)
        {
            int gap = other.Force - c.Force;
            SetForceRank(game, c, c.ForceRank + Math.Max(min, gap > 0 ? Pct(gap, pct) : 0));
        }
        if (luke is not null && vader is not null)
        {
            Story.SetLukeKnowsHeritage(game, luke);
            if (!luke.Captured && luke.Force < g.HeritageWoundMaxForce)
            {
                Missions.ApplyWound(game, luke,
                    game.Random.Roll(g.HeritageWoundRoll, DrawSite.HeritageWound) + g.HeritageWoundAdd);
            }

            if (!luke.Captured)
            {
                Gain(luke, vader, g.LukeVaderForceMinGain, g.LukeVaderForcePercent);
            }
        }
        if (luke is not null && pal is not null && !luke.Captured)
        {
            Gain(luke, pal, g.LukePalpatineForceMinGain, g.LukePalpatineForcePercent);
        }

        if (leia is not null && vader is not null && !leia.Captured && leia.KnownJedi)
        {
            Gain(leia, vader, g.LeiaVaderForceMinGain, g.LeiaVaderForcePercent);
        }

        if (leia is not null && pal is not null && !leia.Captured && leia.KnownJedi)
        {
            Gain(leia, pal, g.LeiaPalpatineForceMinGain, g.LeiaPalpatineForcePercent);
        }
    }

    // Other Force growth.

    /// <summary>
    /// Evasion success extra (Luke, Leia), on every success (the base returns nonzero for real characters): ForceRank
    /// += LukeEvasionForceGain (Luke) / LeiaEvasionForceGain (Leia, only if ForceAware).
    /// </summary>
    internal static void EvasionGain(GameState game, Agent a)
    {
        if (a is not Character c)
        {
            return;
        }

        if (c.Ref == Refs.Luke)
        {
            SetForceRank(game, c, c.ForceRank + game.Rules.LukeEvasionForceGain);
        }
        else if (c.Ref == Refs.Leia && c.KnownJedi)
        {
            SetForceRank(game, c, c.ForceRank + game.Rules.LeiaEvasionForceGain);
        }
    }

    /// <summary>
    /// Force discovery timer action, discoverer T with DiscoveringForceUser: every character [48, 60) directly
    /// in T's parent, Usable, of T's owner (key order), not Captured, not OnMission, != T, ForcePotential and not
    /// ForceAware: Leia only when T is Luke knowing his heritage (Leia KnowsHeritage := 1); then ForceAware := 1 (rank
    /// roll) and T's ForceUserDiscoveredKey := it (written on the discoverer; a change posts UI discovered from T's
    /// live views).
    /// </summary>
    internal static void Discover(GameState game, Character t)
    {
        if (!t.ForceActive || t.Container is not { } parent)
        {
            return;
        }

        foreach (Character c in parent.Contents.OfType<Character>()
            .Where(c => Family.Of(c.Type) < Families.SpecialForce && c.Usable && c.Owner == t.Owner).ToList())
        {
            if (c.Captured || c.OnMission || c == t || !c.JediPotential || c.KnownJedi)
            {
                continue;
            }

            if (c.Ref == Refs.Leia)
            {
                if (t.Ref != Refs.Luke || !t.KnowsHeritage)
                {
                    continue;
                }

                c.KnowsHeritage = true;
            }
            SetForceAware(game, c);
            if (t.DiscoveredForceUser == c)
            {
                continue;
            }

            t.DiscoveredForceUser = c;
            game.StoryPost(StoryPostKind.ForceUserDiscovered, t, 0, 1, c);
        }
    }
}
