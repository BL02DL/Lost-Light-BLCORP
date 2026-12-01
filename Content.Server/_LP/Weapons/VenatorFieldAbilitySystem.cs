using Content.Shared.Explosion.EntitySystems;
using Content.Shared._LP.Venator;
using Content.Shared._LP.Venator.Components;
using Content.Shared._LP.Venator.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Physics.Events;
using Content.Shared.Stunnable;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Content.Shared.UserInterface;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using System.Numerics;
using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos.Components;
using Robust.Server.Audio;
using Robust.Shared.Audio;

namespace Content.Server._LP.Weapons;

/// <summary>
/// Server-side resolution for Venator's grenade and snap trap.
/// Spawn entities carrying the matching components from their action handlers.
/// </summary>
public sealed partial class VenatorFieldAbilitySystem : EntitySystem
{
    private static readonly ProtoId<DamageTypePrototype> HolyDamageType = "Holy";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedExplosionSystem _explosions = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedStealthSystem _stealth = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VenatorSystem _venator = default!;
    [Dependency] private UserInterfaceSystem _uiSystem = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private AudioSystem _audio = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VenatorGrenadeComponent, MapInitEvent>(OnGrenadeMapInit);
        SubscribeLocalEvent<VenatorSnapTrapComponent, MapInitEvent>(OnTrapMapInit);
        SubscribeLocalEvent<VenatorSnapTrapComponent, StartCollideEvent>(OnTrapCollide);
        SubscribeLocalEvent<VenatorBurningComponent, DamageModifyEvent>(OnBurningDamageModify);
    }

    private void OnGrenadeMapInit(Entity<VenatorGrenadeComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.DetonateAt = _timing.CurTime + ent.Comp.Fuse;
    }

    private void OnTrapMapInit(Entity<VenatorSnapTrapComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.ArmedAt = _timing.CurTime + ent.Comp.ArmDelay;
        ent.Comp.ExpiresAt = _timing.CurTime + ent.Comp.Lifetime;
    }

    private void OnBurningDamageModify(Entity<VenatorBurningComponent> ent, ref DamageModifyEvent args)
    {
        if (!args.CanHeal)
            return;

        // Negative damage values represent healing. Burning targets receive only 70%
        // of incoming healing while the debuff remains active.
        foreach (var type in args.Damage.DamageDict.Keys.ToArray())
        {
            var amount = args.Damage.DamageDict[type];
            if (amount < FixedPoint2.Zero)
                args.Damage.DamageDict[type] = amount * FixedPoint2.New(0.7);
        }
    }

    private void ApplyConsecratingBurn(EntityUid grenadeUid, VenatorGrenadeComponent grenade)
    {
        var center = _transform.GetMapCoordinates(grenadeUid);
        var radiusSquared = grenade.BurnRadius * grenade.BurnRadius;
        var query = EntityQueryEnumerator<MobStateComponent, DamageableComponent>();
        while (query.MoveNext(out var targetUid, out var mob, out _))
        {
            if (mob.CurrentState != MobState.Alive || targetUid == grenade.Thrower)
                continue;

            var target = _transform.GetMapCoordinates(targetUid);
            if (target.MapId != center.MapId ||
                Vector2.DistanceSquared(center.Position, target.Position) > radiusSquared)
                continue;

            // Apply the station's real fire state as well as Venator's holy damage-over-time.
            // Some mobs are fireproof/non-flammable; those still receive the consecrating burn.
            if (TryComp<FlammableComponent>(targetUid, out var flammable))
            {
                _flammable.AdjustFireStacks(targetUid, 3f, flammable);
                _flammable.Ignite(targetUid, grenadeUid, flammable, grenade.Thrower);
            }

            var burning = EnsureComp<VenatorBurningComponent>(targetUid);
            burning.ExpiresAt = _timing.CurTime + grenade.BurnDuration;
            burning.NextDamageAt = _timing.CurTime + TimeSpan.FromSeconds(1);
            burning.DamagePerTick = grenade.BurnDamagePerSecond;
            if (!grenade.RewardGranted && grenade.Weapon is { } weapon)
            {
                // One reward per successful grenade action, regardless of how many
                // targets are caught in the blast. Never award per target or per tick.
                _venator.GrantUpgradePoint(weapon);
                UpdateUpgradeUi(weapon);
                grenade.RewardGranted = true;
            }

        }
    }


    private void UpdateUpgradeUi(EntityUid weapon, EntityUid? excludedTrap = null)
    {
        if (!TryComp<VenatorComponent>(weapon, out var venator) ||
            !_uiSystem.HasUi(weapon, VenatorUiKey.Key))
            return;

        var trapCount = CountActiveTraps(weapon, excludedTrap);
        var trapLimit = venator.UnlockedUpgrades.Contains(VenatorUpgrade.SnapTrapCapacity) ? 3 : 2;
        _uiSystem.SetUiState(weapon, VenatorUiKey.Key, new VenatorUpgradeMenuState(
            venator.UpgradeLevel,
            venator.ProgressionGoodDeeds,
            venator.UpgradePoints,
            venator.UnlockedUpgrades.ToList(),
            trapCount,
            trapLimit));
    }

    private int CountActiveTraps(EntityUid weapon, EntityUid? excludedTrap = null)
    {
        var count = 0;
        var query = EntityQueryEnumerator<VenatorSnapTrapComponent>();
        while (query.MoveNext(out var uid, out var trap))
        {
            if (uid == excludedTrap || trap.Weapon != weapon || trap.Consumed)
                continue;

            count++;
        }

        return count;
    }

    private void OnTrapCollide(Entity<VenatorSnapTrapComponent> ent, ref StartCollideEvent args)
    {
        if (ent.Comp.Consumed || _timing.CurTime < ent.Comp.ArmedAt || args.OtherEntity == ent.Owner || args.OtherEntity == ent.Comp.Placer)
            return;

        if (!TryComp<MobStateComponent>(args.OtherEntity, out var mob) || mob.CurrentState != MobState.Alive)
            return;

        ent.Comp.Consumed = true;
        _audio.PlayPvs(new SoundPathSpecifier("/Audio/Items/snap.ogg"), ent.Owner);
        var holy = _prototypes.Index(HolyDamageType);
        _damageable.TryChangeDamage(args.OtherEntity,
            new DamageSpecifier(holy, FixedPoint2.New(ent.Comp.Damage)), origin: ent.Comp.Placer);
        _stun.TryAddStunDuration(args.OtherEntity, ent.Comp.RootDuration);
        var revealed = EnsureComp<VenatorRevealedComponent>(args.OtherEntity);
        revealed.ExpiresAt = _timing.CurTime + ent.Comp.RevealDuration;
        if (TryComp<StealthComponent>(args.OtherEntity, out var stealth) &&
            _stealth.GetVisibility(args.OtherEntity, stealth) < 1f)
        {
            revealed.WasStealthed = true;
            _stealth.SetEnabled(args.OtherEntity, false, stealth);
        }
        // One progression reward for a successfully activated trap; it cannot
        // be farmed by repeated collision ticks or by hitting multiple targets.
        if (ent.Comp.Weapon is { } weapon)
        {
            _venator.GrantUpgradePoint(weapon);
            UpdateUpgradeUi(weapon, ent.Owner);
        }
        QueueDel(ent.Owner);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var grenades = EntityQueryEnumerator<VenatorGrenadeComponent>();
        while (grenades.MoveNext(out var uid, out var grenade))
        {
            if (now < grenade.DetonateAt)
                continue;

            ApplyConsecratingBurn(uid, grenade);
            _audio.PlayPvs(new SoundPathSpecifier("/Audio/Effects/Explosion/explosion1.ogg"), uid);
            _explosions.QueueExplosion(
                uid,
                grenade.ExplosionType,
                grenade.Intensity,
                grenade.Slope,
                grenade.MaxTileIntensity,
                user: grenade.Thrower,
                addLog: false);

            QueueDel(uid);
        }

        var holy = _prototypes.Index(HolyDamageType);
        var burningTargets = EntityQueryEnumerator<VenatorBurningComponent>();
        while (burningTargets.MoveNext(out var burningUid, out var burning))
        {
            if (now >= burning.ExpiresAt)
            {
                RemComp<VenatorBurningComponent>(burningUid);
                continue;
            }

            if (now < burning.NextDamageAt)
                continue;

            _damageable.TryChangeDamage(burningUid,
                new DamageSpecifier(holy, FixedPoint2.New(burning.DamagePerTick)));
            burning.NextDamageAt = now + TimeSpan.FromSeconds(1);
        }

        var revealedTargets = EntityQueryEnumerator<VenatorRevealedComponent>();
        while (revealedTargets.MoveNext(out var targetUid, out var revealed))
        {
            if (now >= revealed.ExpiresAt)
            {
                if (revealed.WasStealthed && TryComp<StealthComponent>(targetUid, out var stealth))
                    _stealth.SetEnabled(targetUid, true, stealth);

                RemComp<VenatorRevealedComponent>(targetUid);
            }
        }

        var traps = EntityQueryEnumerator<VenatorSnapTrapComponent>();
        while (traps.MoveNext(out var uid, out var trap))
        {
            if (now >= trap.ExpiresAt)
            {
                trap.Consumed = true;
                if (trap.Weapon is { } weapon)
                    UpdateUpgradeUi(weapon, uid);
                QueueDel(uid);
            }
        }
    }
}
