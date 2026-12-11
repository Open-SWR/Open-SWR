namespace OpenSWR.Sim;

/// <summary>Tactical voice request numbers: Alliance and Empire (suffix Empire) number of each trigger.</summary>
public static class TacticalVoice
{
    /// <summary>Alliance voice: battle start.</summary>
    public const int BattleStart = 32;
    /// <summary>Empire voice: battle start.</summary>
    public const int BattleStartEmpire = 154;
    /// <summary>Alliance voice: own ship ordered to a nav point.</summary>
    public const int ShipToNav = 33;
    /// <summary>Empire voice: own ship ordered to a nav point.</summary>
    public const int ShipToNavEmpire = 155;
    /// <summary>Alliance voice: task force k or a multi-selection to a nav point, plus k.</summary>
    public const int TaskForceToNav = 34;
    /// <summary>Empire voice: task force k or a multi-selection to a nav point, plus k.</summary>
    public const int TaskForceToNavEmpire = 156;
    /// <summary>Alliance voice: fighter group ordered to a nav point, request number plus colour.</summary>
    public const int FighterGroupToNav = 42;
    /// <summary>Empire voice: fighter group ordered to a nav point, request number plus colour.</summary>
    public const int FighterGroupToNavEmpire = 164;
    /// <summary>Alliance voice: unnumbered task force reached its nav point, targets pending.</summary>
    public const int UnnumberedTaskForceAtNav = 46;
    /// <summary>Empire voice: unnumbered task force reached its nav point, targets pending.</summary>
    public const int UnnumberedTaskForceAtNavEmpire = 168;
    /// <summary>Alliance voice: task force k reached its nav point, request number plus k.</summary>
    public const int TaskForceAtNav = 47;
    /// <summary>Empire voice: task force k reached its nav point, request number plus k.</summary>
    public const int TaskForceAtNavEmpire = 169;
    /// <summary>Alliance voice: fighter group reached its nav point, request number plus colour.</summary>
    public const int FighterGroupAtNav = 55;
    /// <summary>Empire voice: fighter group reached its nav point, request number plus colour.</summary>
    public const int FighterGroupAtNavEmpire = 177;
    /// <summary>Alliance voice: ship attack.</summary>
    public const int ShipAttack = 59;
    /// <summary>Empire voice: ship attack.</summary>
    public const int ShipAttackEmpire = 181;
    /// <summary>Alliance voice: task force k attack, request number plus k.</summary>
    public const int TaskForceAttack = 60;
    /// <summary>Empire voice: task force k attack, request number plus k.</summary>
    public const int TaskForceAttackEmpire = 182;
    /// <summary>Alliance voice: fighter group attack, request number plus colour.</summary>
    public const int FighterGroupAttack = 68;
    /// <summary>Empire voice: fighter group attack, request number plus colour.</summary>
    public const int FighterGroupAttackEmpire = 190;
    /// <summary>Alliance voice: unnumbered task force: target destroyed, nothing left to do.</summary>
    public const int UnnumberedTaskForceDone = 72;
    /// <summary>Empire voice: unnumbered task force: target destroyed, nothing left to do.</summary>
    public const int UnnumberedTaskForceDoneEmpire = 194;
    /// <summary>Alliance voice: task force k: target destroyed, nothing left to do, request number plus k.</summary>
    public const int TaskForceDone = 73;
    /// <summary>Empire voice: task force k: target destroyed, nothing left to do, request number plus k.</summary>
    public const int TaskForceDoneEmpire = 195;
    /// <summary>Alliance voice: fighter group target destroyed, nothing left to do, plus colour.</summary>
    public const int FighterGroupDone = 81;
    /// <summary>Empire voice: fighter group target destroyed, nothing left to do, plus colour.</summary>
    public const int FighterGroupDoneEmpire = 203;
    /// <summary>Alliance voice: enemy destroyed by a shooter without a numbered task force.</summary>
    public const int EnemyDestroyed = 85;
    /// <summary>Empire voice: enemy destroyed by a shooter without a numbered task force.</summary>
    public const int EnemyDestroyedEmpire = 207;
    /// <summary>Alliance voice: enemy destroyed by a ship of task force k, request number plus k.</summary>
    public const int TaskForceKill = 86;
    /// <summary>Empire voice: enemy destroyed by a ship of task force k, request number plus k.</summary>
    public const int TaskForceKillEmpire = 208;
    /// <summary>Alliance voice: enemy destroyed by a fighter group, request number plus colour.</summary>
    public const int FighterGroupKill = 94;
    /// <summary>Empire voice: enemy destroyed by a fighter group, request number plus colour.</summary>
    public const int FighterGroupKillEmpire = 216;
    /// <summary>Alliance voice: unit lost, no numbered group.</summary>
    public const int UnitLost = 98;
    /// <summary>Empire voice: unit lost, no numbered group.</summary>
    public const int UnitLostEmpire = 220;
    /// <summary>Alliance voice: ship of task force k lost, request number plus k.</summary>
    public const int TaskForceShipLost = 99;
    /// <summary>Empire voice: ship of task force k lost, request number plus k.</summary>
    public const int TaskForceShipLostEmpire = 221;
    /// <summary>Alliance voice: fighter lost, request number plus colour.</summary>
    public const int FighterLost = 107;
    /// <summary>Empire voice: fighter lost, request number plus colour.</summary>
    public const int FighterLostEmpire = 229;
    /// <summary>Alliance voice: tactic order of task force k, request number plus k.</summary>
    public const int TaskForceTactic = 111;
    /// <summary>Empire voice: tactic order of task force k, request number plus k.</summary>
    public const int TaskForceTacticEmpire = 237;
    /// <summary>Alliance voice: own ship: escort or mission order.</summary>
    public const int ShipMission = 119;
    /// <summary>Empire voice: own ship: escort or mission order.</summary>
    public const int ShipMissionEmpire = 245;
    /// <summary>Alliance voice: task force k mission order, request number plus k.</summary>
    public const int TaskForceMission = 120;
    /// <summary>Empire voice: task force k mission order, request number plus k.</summary>
    public const int TaskForceMissionEmpire = 246;
    /// <summary>Alliance voice: fighter group mission order, request number plus colour.</summary>
    public const int FighterGroupMission = 128;
    /// <summary>Empire voice: fighter group mission order, request number plus colour.</summary>
    public const int FighterGroupMissionEmpire = 254;
    /// <summary>Alliance voice: multi-selection order without a free slot.</summary>
    public const int NoFreeSlot = 132;
    /// <summary>Empire voice: multi-selection order without a free slot.</summary>
    public const int NoFreeSlotEmpire = 258;
    /// <summary>Alliance voice: character aboard lost.</summary>
    public const int CharacterAboardLost = 134;
    /// <summary>Empire voice: character aboard lost.</summary>
    public const int CharacterAboardLostEmpire = 260;
    /// <summary>Alliance voice: fighter group recovered, request number plus colour.</summary>
    public const int FighterGroupRecovered = 135;
    /// <summary>Empire voice: fighter group recovered, request number plus colour.</summary>
    public const int FighterGroupRecoveredEmpire = 261;
    /// <summary>Alliance voice: fighter group without a carrier, request number plus colour.</summary>
    public const int FighterGroupNoCarrier = 139;
    /// <summary>Empire voice: fighter group without a carrier, request number plus colour.</summary>
    public const int FighterGroupNoCarrierEmpire = 265;
    /// <summary>Alliance voice: withdraw ordered.</summary>
    public const int WithdrawOrdered = 143;
    /// <summary>Empire voice: withdraw ordered.</summary>
    public const int WithdrawOrderedEmpire = 269;
    /// <summary>Alliance voice: Death Star attack possible.</summary>
    public const int DeathStarAttackPossible = 146;
    /// <summary>Empire voice: Death Star attack possible.</summary>
    public const int DeathStarAttackPossibleEmpire = 284;
    /// <summary>Alliance voice: withdraw pressed while an own capital ship cannot jump.</summary>
    public const int CannotJump = 149;
    /// <summary>Empire voice: withdraw pressed while an own capital ship cannot jump.</summary>
    public const int CannotJumpEmpire = 270;
    /// <summary>Alliance battle end voice: end flag S[0] (TacticalBattle.EndVoice).</summary>
    public const int BattleEnd = 150;
    /// <summary>Alliance battle end voice: end flags S[1] and S[2] (TacticalBattle.EndVoice).</summary>
    public const int BattleEndS1S2 = 151;
    /// <summary>Alliance battle end voice: end flag S[1] (TacticalBattle.EndVoice).</summary>
    public const int BattleEndS1 = 152;
    /// <summary>Alliance battle end voice: end flag S[3] (TacticalBattle.EndVoice).</summary>
    public const int BattleEndS3 = 153;
    /// <summary>Empire battle end voice: end flag S[2].</summary>
    public const int BattleEndEmpire = 280;
    /// <summary>Empire battle end voice: end flags S[3] and S[0].</summary>
    public const int BattleEndEmpireS3S0 = 281;
    /// <summary>Empire battle end voice: end flag S[3].</summary>
    public const int BattleEndEmpireS3 = 282;
    /// <summary>Empire battle end voice: end flag S[1].</summary>
    public const int BattleEndEmpireS1 = 283;
    /// <summary>
    /// Death Star scene voices: present, superlaser fired by the Alliance, shielded, too few fighters.
    /// </summary>
    public const int DeathStarPresent = 144, SuperlaserFiredAlliance = 145, DeathStarShielded = 147,
        TooFewFighters = 148;
    /// <summary>Superlaser and run voices: fired, charged, started, in progress, commentary.</summary>
    public const int SuperlaserFired = 273, SuperlaserCharged = 275, RunStarted = 277, RunInProgress = 285,
        RunCommentary = 286;
}

/// <summary>
/// Playback of the tactical sound manager (the front end's players): start one WAVE, test it, stop it.
/// </summary>
public interface ITacticalSoundSink
{
    /// <summary>
    /// Starts WAVE <paramref name="wave"/> of <paramref name="module"/> once; null when the module has no such
    /// resource.
    /// </summary>
    object? Start(string module, int wave);
    /// <summary>True while the sound behind the handle still plays.</summary>
    bool Playing(object handle);
    /// <summary>Stops the sound behind the handle.</summary>
    void Stop(object handle);
}

/// <summary>
/// The tactical sound manager. Request(n, q) takes a serial and the request time; n above 316 is dropped. The module is
/// TACTICAL.DLL for n below BattleStart, else the local side's voice module (VOICEFXA.DLL for side index 0,
/// VOICEFXE.DLL otherwise).
/// Classes: effects 0 to 31 (at most 5 playing, a pending request dropped after 225 ms), voices BattleStart to
/// RunInProgress (1 playing, 8000 ms, or 32000 ms while paused), run commentary RunCommentary to 316 (1 playing,
/// 3000 ms), independent of each other. A request starts when its class has room; otherwise q = 0 drops it and q = 1
/// queues it. Every frame, and before each request, finished sounds leave the playing list and the pending queue is
/// walked oldest first: stale requests are dropped, and the others start while their class has room. The variant is
/// picked when a request tries to start (also on a retry), from the presentation generator, never the battle's. A
/// request whose WAVE the loaded module lacks is dropped silently. No 3-D sound.
/// </summary>
public sealed class TacticalSounds(int local, ITacticalSoundSink sink, Func<int, int> pick)
{
    sealed record Request(int Serial, int N, double Time);

    readonly List<Request> _pending = [];
    readonly List<(int Serial, SoundClass Class, object Handle)> _playing = [];
    int _serial;

    /// <summary>The world's pause counter is not zero: the voice timeout is 32000 ms.</summary>
    public bool Paused { get; set; }

    /// <summary>Sound classes, each with its own playing limit and pending timeout.</summary>
    public enum SoundClass
    {
        /// <summary>Battle effects (requests below the first voice).</summary>
        Effect,
        /// <summary>Voices up to the run commentary.</summary>
        Voice,
        /// <summary>The Death Star run commentary.</summary>
        RunCommentary,
    }

    /// <summary>Class of request n.</summary>
    public static SoundClass Class(int n) => n < TacticalVoice.BattleStart ? SoundClass.Effect
        : n < TacticalVoice.RunCommentary ? SoundClass.Voice : SoundClass.RunCommentary;

    /// <summary>First TACTICAL WAVE id of the effect table.</summary>
    const int EffectWaveBase = 13000;
    /// <summary>WAVE id of the voice <see cref="TacticalVoice.BattleStart"/>.</summary>
    const int VoiceWaveBase = 14001;
    /// <summary>WAVE id of the voice <see cref="TacticalVoice.BattleStartEmpire"/>.</summary>
    const int EmpireVoiceWaveBase = 15001;

    static int Limit(SoundClass c) => c == SoundClass.Effect ? 5 : 1;

    double Timeout(SoundClass c) => c switch
    {
        SoundClass.Effect => 225,
        SoundClass.RunCommentary => 3000,
        _ => Paused ? 32000 : 8000,
    };

    /// <summary>Variants of an effect id: 4 for 0-2, 2 for 3-5, 3 for 9-19, 1 for the rest (voices too).</summary>
    public static int Variants(int n) => n switch { <= 2 => 4, <= 5 => 2, >= 9 and <= 19 => 3, _ => 1 };

    /// <summary>
    /// Module and WAVE of request n, variant v: effects are TACTICAL 13000 plus the table base (ids in order, variants
    /// contiguous); voices BattleStart to BattleEndS3 map to 14001 + (n - BattleStart), BattleStartEmpire to 316 map to
    /// 15001 + (n - BattleStartEmpire), in the local side's voice module.
    /// </summary>
    public static (string Module, int Wave) Resource(int n, int v, int local)
    {
        if (n < TacticalVoice.BattleStart)
        {
            int b = EffectWaveBase;
            for (int i = 0; i < n; i++)
            {
                b += Variants(i);
            }

            return ("TACTICAL.DLL", b + v);
        }
        return (local == 0 ? "VOICEFXA.DLL" : "VOICEFXE.DLL", n <= TacticalVoice.BattleEndS3
            ? VoiceWaveBase + (n - TacticalVoice.BattleStart)
            : EmpireVoiceWaveBase + (n - TacticalVoice.BattleStartEmpire));
    }

    /// <summary>Request(n, q): the serial of the request (started or queued), null when dropped.</summary>
    public int? Play(int n, bool queue, double now)
    {
        if (n is < 0 or > 316)
        {
            return null;
        }

        Update(now);
        var r = new Request(++_serial, n, now);
        bool? started = TryStart(r);
        if (started is true)
        {
            return r.Serial;
        }

        if (started is null || !queue)
        {
            return null;
        }

        _pending.Add(r);
        return r.Serial;
    }

    /// <summary>
    /// Per frame: finished sounds leave the playing list; the pending queue oldest first: stale (now - request time
    /// &gt; its class timeout) dropped, the others start while their class has room.
    /// </summary>
    public void Update(double now)
    {
        _playing.RemoveAll(p => !sink.Playing(p.Handle));
        foreach (Request r in _pending.OrderBy(r => r.Serial).ToList())
        {
            SoundClass c = Class(r.N);
            if (now - r.Time > Timeout(c))
            { _pending.Remove(r); continue; }
            if (TryStart(r) is not false)
            {
                _pending.Remove(r);
            }
        }
    }

    /// <summary>True started, false no room in its class, null no resource (dropped).</summary>
    bool? TryStart(Request r)
    {
        SoundClass c = Class(r.N);
        if (_playing.Count(p => p.Class == c) >= Limit(c))
        {
            return false;
        }

        int n = Variants(r.N);
        (string module, int wave) = Resource(r.N, n > 1 ? pick(n) : 0, local);
        if (sink.Start(module, wave) is not { } h)
        {
            return null;
        }

        _playing.Add((r.Serial, c, h));
        return true;
    }

    /// <summary>A request is playing (started and not finished at the last update).</summary>
    public bool IsPlaying(int serial) => _playing.Any(p => p.Serial == serial);

    /// <summary>Stops a request by its serial, playing or pending.</summary>
    public void Stop(int serial)
    {
        foreach ((int Serial, SoundClass Class, object Handle) p in _playing.Where(p => p.Serial == serial).ToList())
        {
            sink.Stop(p.Handle);
            _playing.Remove(p);
        }
        _pending.RemoveAll(r => r.Serial == serial);
    }

    /// <summary>
    /// One frame of a mode's selection sound. <paramref name="handle"/> is the mode's sound handle (null = 0). A
    /// playing sound is kept, or stopped and cleared when paused. A sound that is not playing (never asked, dropped, or
    /// finished; a finished one keeps its handle, so it is never repeated) is requested with q = 0 only while the
    /// handle is null, not paused and not
    /// <paramref name="skip"/>. A request dropped for room returns null and is asked again next frame. Returns the new
    /// handle.
    /// </summary>
    public int? Selection(int? handle, int n, bool paused, bool skip, double now)
    {
        if (handle is { } h && IsPlaying(h))
        {
            if (!paused)
            {
                return h;
            }

            Stop(h);
            return null;
        }
        return handle is null && !paused && !skip ? Play(n, false, now) : handle;
    }

    /// <summary>Teardown, and before the outcome movies: everything stops.</summary>
    public void StopAll()
    {
        foreach ((int Serial, SoundClass Class, object Handle) p in _playing)
        {
            sink.Stop(p.Handle);
        }

        _playing.Clear();
        _pending.Clear();
    }
}

/// <summary>
/// Sound-effect request numbers (ids 0 to 31, <see cref="TacticalBattle.Sounds"/>). The numbers are the original's; the
/// names are the sites that request them. Meaning in the original is unknown beyond these uses.
/// </summary>
public static class TacticalEffectSound
{
    /// <summary>Laser shot of a capital ship.</summary>
    public const int LaserCapital = 0;
    /// <summary>Laser shot of a fighter: LaserFighter + side index (3 Alliance, 4 Empire).</summary>
    public const int LaserFighter = 3;
    /// <summary>Turbolaser and torpedo shots.</summary>
    public const int TurbolaserShot = 1;
    /// <summary>Ion shot sound of a capital ship.</summary>
    public const int IonCapital = 2;
    /// <summary>Ion shot sound of a fighter.</summary>
    public const int IonFighter = 5;
    /// <summary>Sound of a laser hit on a shield.</summary>
    public const int LaserShieldHit = 13;
    /// <summary>Sound of a hit on a shield by the other shots (turbolaser, torpedo).</summary>
    public const int OtherShieldHit = 12;
    /// <summary>Sound of an ion hit on a shield.</summary>
    public const int IonShieldHit = 14;
    /// <summary>Sound of a laser hit on the hull.</summary>
    public const int LaserHullHit = 18;
    /// <summary>Sound of a hit on the hull by the other shots.</summary>
    public const int OtherHullHit = 17;
    /// <summary>Ion overflow (shield broken by an ion shot).</summary>
    public const int IonOverflowHit = 19;
    /// <summary>Superlaser fired.</summary>
    public const int SuperlaserFire = 20;
    /// <summary>Sound of a tractor beam started (first holder).</summary>
    public const int TractorHold = 6;
    /// <summary>Sound of a tractor beam released (last holder).</summary>
    public const int TractorRelease = 7;
    /// <summary>Fighter launched from a hangar.</summary>
    public const int FighterLaunch = 27;
    /// <summary>Jump-in intro sound of a fighter, for each unit of the local side at the start.</summary>
    public const int FighterJumpIn = 28;
    /// <summary>Jump-in intro sound of a capital ship, for each unit of the local side at the start.</summary>
    public const int CapitalJumpIn = 30;
    /// <summary>Jump-out (hyperspace) start sound of a fighter.</summary>
    public const int FighterJumpOut = 29;
    /// <summary>Jump-out (hyperspace) start sound of a capital ship.</summary>
    public const int CapitalJumpOut = 31;
    /// <summary>Explosion of a destroyed fighter or capital ship of hull maximum below 1100.</summary>
    public const int ExplosionSmall = 9;
    /// <summary>Explosion of a destroyed capital ship of hull maximum 1100 to below 2000.</summary>
    public const int ExplosionMedium = 10;
    /// <summary>Explosion of a destroyed capital ship of hull maximum 2000 and above.</summary>
    public const int ExplosionLarge = 11;
    /// <summary>Selection sound of an Empire fighter.</summary>
    public const int SelectionFighterEmpire = 21;
    /// <summary>Selection sound of an Alliance fighter.</summary>
    public const int SelectionFighterAlliance = 22;
    /// <summary>Selection sound of a large capital ship.</summary>
    public const int SelectionCapitalLarge = 23;
    /// <summary>Selection sound of a medium capital ship.</summary>
    public const int SelectionCapitalMedium = 24;
    /// <summary>Selection sound of a small capital ship.</summary>
    public const int SelectionCapitalSmall = 25;
}
