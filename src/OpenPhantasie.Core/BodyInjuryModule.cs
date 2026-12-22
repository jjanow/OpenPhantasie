namespace OpenPhantasie.Core;

/// <summary>One game's monsters for <see cref="P3BodyInjuryModule"/>: who is tall and who has no limbs (0-based ids).</summary>
public sealed record InjuryMonsters(IReadOnlySet<int> Tall, IReadOnlySet<int> Limbless);

/// <summary>
/// The data of <see cref="P3BodyInjuryModule"/> (<c>GameData/shared/injury.json</c>): III's hit-location odds unchanged, and
/// the tall and limbless monsters of the games it can be added to.
/// </summary>
public sealed record InjuryTables(P3HitLocationTable HitLocations, IReadOnlyDictionary<GameId, InjuryMonsters> Monsters);

/// <summary>
/// Phantasie III's body-part injury in Phantasie I and II (<see cref="FeatureModuleRegistry.BodyPartInjury"/>, T5;
/// <c>docs/plan/17-cross-game-modules.md</c> section 3). III's rule unchanged (<see cref="P3BodyAreas"/>,
/// <c>body-areas.md</c>): a melee hit that is large for the HP left injures, breaks or removes an area, on members and
/// monsters; Head / Torso Gone kills, Broken puts Out, a Broken or Gone leg puts Down; a useless right arm forces PARRY.
/// Spells, breath, traps and thrown rocks take HP only. Without the module no character or monster has a body
/// (<see cref="Character.BodyCondition"/>, <see cref="Monster.Body"/> stay null), and every rule that reads one is off.
/// </summary>
public sealed class P3BodyInjuryModule(InjuryTables? tables = null) : IDamageModule, IHitChanceModule, IOrderGateModule
{
    public FeatureModuleDescriptor Descriptor => FeatureModuleRegistry.BodyPartInjury;

    private InjuryTables Tables => tables
        ?? throw new InvalidOperationException("p3.body-part-injury needs GameData/shared/injury.json.");

    // ---- The hit -------------------------------------------------------------------------------------------------------

    public void BeforeDamage(DamageHit hit, List<string> log) { }

    public void AfterDamage(DamageHit hit, bool killed, List<string> log) { }

    /// <summary>
    /// The injury step (III roots <c>0xbbb6</c> / <c>0xb116</c>): after the HP loss, before the death test. True when the
    /// head or torso is gone, which kills at any HP.
    /// </summary>
    public bool AfterHpLoss(DamageHit hit, int hpBefore, List<string> log)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (hit.Encounter is not { } enc || hit.Source is not (DamageSource.PartyMelee or DamageSource.MonsterMelee
            or DamageSource.PartyBow))
            return false;
        if (hit.Monster is { } monster)
        {
            var body = monster.Body ??= new P3BodyAreas();
            var own = Tables.Monsters.GetValueOrDefault(enc.Modules.Game);
            var row = own?.Tall.Contains(enc.FirstMonsterId) == true ? P3LocationRow.Tall // the first group's id, as III
                : hit.Source == DamageSource.PartyBow ? P3LocationRow.Bow
                : hit.Aimed ? P3LocationRow.Aim : P3LocationRow.Melee;
            Report(body.TakeHit(hpBefore, hit.Amount, Tables.HitLocations, row, hit.Rng), monster.Name,
                own?.Limbless.Contains(monster.Id) == true, log);
            return body.BodyStatus() == P3Status.Dead;
        }
        if (hit.Member is not { } member)
            return false;
        var areas = P3BodyAreas.Of(member);
        if (areas.TakeHit(hpBefore, hit.Amount, Tables.HitLocations, P3LocationRow.Melee, hit.Rng) is not { } injury)
            return false;
        member.BodyCondition = areas.ToCondition();
        Report(injury, member.Name, limbless: false, log);
        if (areas.BodyStatus() == P3Status.Dead)
            return true;
        Phantasie3Campaign.ApplyBodyStatus(member, areas);
        if (member.Status == CharacterStatus.Out && enc.Party.Members.IndexOf(member) is >= 0 and var i && i < enc.Prep.Length)
            enc.Prep[i].PackedAction = CombatAction.Cleared; // Out: no action, no PARRY
        return false;
    }

    private static void Report(P3Injury? injury, string name, bool limbless, List<string> log)
    {
        if (injury is not { Worsened: true })
            return;
        log.Add(GameText.F("core.injury.x_x_x", name,
            limbless ? GameText.S("core.injury.area.body") : AreaName(injury.Area), StateName(injury.Severity)));
    }

    public static string AreaName(P3BodyArea area) => GameText.S(area switch
    {
        P3BodyArea.Head => "core.injury.area.0",
        P3BodyArea.LeftArm => "core.injury.area.1",
        P3BodyArea.RightArm => "core.injury.area.2",
        P3BodyArea.Torso => "core.injury.area.3",
        P3BodyArea.LeftLeg => "core.injury.area.4",
        _ => "core.injury.area.5",
    });

    /// <summary>"INJURED", "BROKEN" or "GONE" (an Okay area has no word: only hurt ones are named).</summary>
    public static string StateName(P3AreaState state) => GameText.S(state switch
    {
        P3AreaState.Gone => "core.injury.state.3",
        P3AreaState.Broken => "core.injury.state.2",
        _ => "core.injury.state.1",
    });

    // ---- Chances and orders --------------------------------------------------------------------------------------------

    public int PartyMelee(CombatEncounter encounter, Character member, Monster target, int chance, int unit)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(encounter);
        if (member.Status == CharacterStatus.Down)
            chance -= P3Combat.DownAttackerPenalty * unit;
        return P3Combat.TargetChance(chance, Awake(StatusOf(target)), encounter.Rules, unit);
    }

    /// <summary>III: the −40 goes by the group's member 0 (<c>0xb64e</c>); I / II compact on every death, so the first living.</summary>
    public int MonsterMelee(CombatEncounter encounter, MonsterRank group, Character target, int chance, int unit)
    {
        ArgumentNullException.ThrowIfNull(encounter);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(target);
        if (group.Living.FirstOrDefault() is { } first && StatusOf(first) == P3Status.Down)
            chance -= P3Combat.DownAttackerPenalty * unit;
        return P3Combat.TargetChance(chance, Awake(P3Fight.StatusOf(target)), encounter.Rules, unit);
    }

    /// <summary>A chance against <paramref name="target"/>'s body: doubled while it is Out or Down; unchanged without a body.</summary>
    public static int TargetChance(int chance, Monster target, GameOptions rules) =>
        P3Combat.TargetChance(chance, Awake(StatusOf(target)), rules);

    /// <summary>A sleeping target keeps I's / II's rule (no bonus): sleep is not part of the injury rules.</summary>
    private static P3Status Awake(P3Status status) => status == P3Status.Asleep ? P3Status.Okay : status;

    /// <summary>A right arm Broken or Gone makes every order PARRY (root <c>0xb550</c>); I's / II's PARRY rolls as usual.</summary>
    public bool TryGate(in CombatOrderRequest request, IRandomSource rng, out int packedAction)
    {
        packedAction = CombatAction.Cleared;
        if (!ForcesParry(request.Member))
            return false;
        packedAction = CombatOrders.ParryRoll(request.Member, rng);
        return true;
    }

    public bool ForcesParry(Character member) => P3BodyAreas.Of(member).ForcesParry;

    /// <summary>
    /// The cast button outside a fight (III root <c>0x8d8a</c>, and its manual): no spell while Out or with the right arm
    /// Broken or Gone. Nothing without a body.
    /// </summary>
    public static bool BarsFieldCast(Character member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return member.BodyCondition is not null
            && (member.Status == CharacterStatus.Out || P3BodyAreas.Of(member).ForcesParry);
    }

    // ---- Status from the body, for the shared rules ----------------------------------------------------------------------

    /// <summary>A monster's status from its HP, its sleep flag and its body; no body (the module is off): as I / II.</summary>
    public static P3Status StatusOf(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        if (!monster.IsAlive)
            return P3Status.Dead;
        var asleep = monster.StatusFlags.HasFlag(MonsterStatusFlags.Asleep);
        return monster.Body?.BodyStatus(asleep) ?? (asleep ? P3Status.Asleep : P3Status.Okay);
    }

    /// <summary>
    /// "Status := OK" wherever I / II write it (waking, a fight's start and end): OK, or Out / Down when the member's body
    /// says so (root <c>0x107b</c>). Without a body plain OK.
    /// </summary>
    public static void SetAwake(Character member)
    {
        ArgumentNullException.ThrowIfNull(member);
        member.Status = CharacterStatus.Ok;
        if (member.BodyCondition is null)
            return;
        var body = P3BodyAreas.Of(member);
        if (body.BodyStatus() != P3Status.Dead)
            Phantasie3Campaign.ApplyBodyStatus(member, body);
    }

    /// <summary>A member raised from the dead: status OK with a whole body (III's Resurrection, root <c>0x18b6</c>).</summary>
    public static void Raise(Character member)
    {
        ArgumentNullException.ThrowIfNull(member);
        member.Status = CharacterStatus.Ok;
        if (member.BodyCondition is not null)
            member.BodyCondition = new P3BodyAreas().ToCondition();
    }

    /// <summary>Cure points on a member's body (Healing I–IV, a Healing Potion), then the status; nothing without a body.</summary>
    public static void Cure(Character member, int points, GameOptions? rules) =>
        Heal(member, body => body.Heal(points, rules ?? GameOptions.ManualPhantasieI));

    /// <summary>An inn stay's body part: 1 Break or 2 Injuries (D3-015 manual); not for the dead, nothing without a body.</summary>
    public static void InnStay(Character member, GameOptions? rules)
    {
        ArgumentNullException.ThrowIfNull(member);
        if (member.Status != CharacterStatus.Dead)
            Heal(member, body => body.InnStay(inTown: true, rules ?? GameOptions.ManualPhantasieI));
    }

    private static void Heal(Character member, Action<P3BodyAreas> heal)
    {
        ArgumentNullException.ThrowIfNull(member);
        if (member.BodyCondition is null)
            return;
        var body = P3BodyAreas.Of(member);
        if (body.AllOkay)
            return;
        heal(body);
        member.BodyCondition = body.ToCondition();
        Phantasie3Campaign.ApplyBodyStatus(member, body);
    }

    /// <summary>A character moving to another game arrives whole; Out and Down become OK.</summary>
    public static void ResetForTransfer(Character member)
    {
        ArgumentNullException.ThrowIfNull(member);
        if (member.BodyCondition is null)
            return;
        member.BodyCondition = null;
        member.Status = member.BaseStatus;
    }
}
