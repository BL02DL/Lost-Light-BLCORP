using Content.Shared._LP.Venator;
using Content.Shared._LP.Venator.Components;
using Robust.Shared.Timing;
using Robust.Shared.Localization;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Projectiles;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Server._LP.Weapons;

/// <summary>
/// Server-authoritative magazine cycle for Ira Domini.
/// Ira Domini empowers a three-stake magazine; the last stake is blessed.
/// </summary>
public sealed partial class VenatorCrossbowSystem : EntitySystem
{
    private static readonly ProtoId<DamageTypePrototype> PiercingDamageType = "Piercing";
    private static readonly ProtoId<DamageTypePrototype> PureDamageType = "VenatorPure";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private GunSystem _guns = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VenatorCrossbowComponent, AmmoShotEvent>(OnAmmoShot);
        SubscribeLocalEvent<VenatorCrossbowComponent, AttemptShootEvent>(OnAttemptShoot);
        SubscribeLocalEvent<VenatorBlessedStakeComponent, ProjectileHitEvent>(OnBlessedStakeHit);
    }


    private void OnAttemptShoot(Entity<VenatorCrossbowComponent> ent, ref AttemptShootEvent args)
    {
        if (ent.Comp.ReloadAt is { } reloadAt && _timing.CurTime < reloadAt)
        {
            args.Cancelled = true;
            args.Message = Loc.GetString("venator-reloading");
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var activeQuery = EntityQueryEnumerator<VenatorComponent>();
        while (activeQuery.MoveNext(out var venatorUid, out var venator))
        {
            if (!venator.IraDominiLoaded || now < venator.IraDominiExpiresAt)
                continue;

            venator.IraDominiLoaded = false;
            venator.IraDominiStakesRemaining = 0;
            Dirty(venatorUid, venator);
        }

        var query = EntityQueryEnumerator<VenatorCrossbowComponent>();
        while (query.MoveNext(out var uid, out var crossbow))
        {
            if (crossbow.ReloadAt is not { } reloadAt || now < reloadAt)
                continue;

            crossbow.ShotsFired = 0;
            crossbow.ReloadAt = null;

            if (TryComp<BallisticAmmoProviderComponent>(uid, out var ammo))
                _guns.SetBallisticUnspawned((uid, ammo), crossbow.ShotsPerLoad);
        }
    }

    private void OnAmmoShot(Entity<VenatorCrossbowComponent> ent, ref AmmoShotEvent args)
    {
        if (args.FiredProjectiles.Count == 0)
            return;

        TryCompleteReload(ent.Owner);
        if (!TryFireStake(ent.Owner))
            return;

        var empowered = false;
        var blessed = false;
        if (TryComp<VenatorComponent>(ent.Owner, out var venator) &&
            venator.IraDominiLoaded &&
            venator.IraDominiStakesRemaining > 0)
        {
            empowered = true;
            blessed = venator.IraDominiStakesRemaining == 1;
            venator.IraDominiStakesRemaining--;
            if (venator.IraDominiStakesRemaining <= 0)
                venator.IraDominiLoaded = false;

            Dirty(ent.Owner, venator);
        }

        if (!empowered)
            return;

        var bonusDamage = 78;
        var blessedBonus = 95;
        var blessAll = false;
        if (TryComp<VenatorComponent>(ent.Owner, out var upgraded))
        {
            // The Piercing node increases the empowered stakes' physical
            // penetration damage; the pure-damage component is reserved for blessed stakes.
            if (upgraded.UnlockedUpgrades.Contains(VenatorUpgrade.IraDominiPiercing))
                bonusDamage += 65;
            blessAll = upgraded.UnlockedUpgrades.Contains(VenatorUpgrade.IraDominiExecution);
        }

        var piercing = _prototypes.Index(PiercingDamageType).ID;
        var pure = _prototypes.Index(PureDamageType).ID;
        foreach (var projectileUid in args.FiredProjectiles)
        {
            if (!TryComp<ProjectileComponent>(projectileUid, out var projectile))
                continue;

            projectile.Damage.DamageDict[piercing] =
                projectile.Damage.DamageDict.GetValueOrDefault(piercing) + FixedPoint2.New(bonusDamage);
            if (blessed || blessAll)
            {
                projectile.Damage.DamageDict[pure] =
                    projectile.Damage.DamageDict.GetValueOrDefault(pure) + FixedPoint2.New(blessedBonus);
                AddComp<VenatorBlessedStakeComponent>(projectileUid);
            }
            Dirty(projectileUid, projectile);
        }
    }

    private void OnBlessedStakeHit(Entity<VenatorBlessedStakeComponent> ent, ref ProjectileHitEvent args)
    {
        if (!TryComp<DamageableComponent>(args.Target, out var damageable) ||
            !_thresholds.TryGetThresholdForState(args.Target, MobState.Dead, out var maximumHealth) ||
            maximumHealth is null ||
            maximumHealth.Value <= FixedPoint2.Zero)
            return;

        // Ira Domini checks the target's remaining health after the blessed stake's
        // normal hit. If it leaves the target at or below 8%, deal an additional
        // armor-bypassing pure-damage packet equal to 8% of maximum health.
        var projectedDamage = _damageable.GetTotalDamage((args.Target, damageable)) + args.Damage.GetTotal();
        var executeThreshold = maximumHealth.Value * FixedPoint2.New(0.92);
        if (projectedDamage < executeThreshold)
            return;

        var pure = _prototypes.Index(PureDamageType).ID;
        var executeDamage = maximumHealth.Value * FixedPoint2.New(0.08);
        args.Damage.DamageDict[pure] =
            args.Damage.DamageDict.GetValueOrDefault(pure) + executeDamage;
    }

    /// <summary>Records one successful ballistic shot in the three-stake magazine.</summary>
    public bool TryFireStake(EntityUid uid)
    {
        if (!TryComp<VenatorCrossbowComponent>(uid, out var crossbow))
            return false;

        var now = _timing.CurTime;
        if (crossbow.ReloadAt is { } reloadAt && now < reloadAt)
            return false;

        if (crossbow.ShotsFired >= crossbow.ShotsPerLoad)
            return false;

        crossbow.ShotsFired++;

        if (crossbow.ShotsFired >= crossbow.ShotsPerLoad)
        {
            var reloadSeconds = crossbow.ReloadCooldown;
            crossbow.ReloadAt = now + TimeSpan.FromSeconds(reloadSeconds);
        }

        return true;
    }

    /// <summary>Completes the timed reload when the weapon is next interacted with.</summary>
    public bool TryCompleteReload(EntityUid uid)
    {
        if (!TryComp<VenatorCrossbowComponent>(uid, out var crossbow) ||
            crossbow.ReloadAt is not { } reloadAt ||
            _timing.CurTime < reloadAt)
            return false;

        crossbow.ShotsFired = 0;
        crossbow.ReloadAt = null;
        return true;
    }

    public TimeSpan GetReloadRemaining(EntityUid uid)
    {
        if (!TryComp<VenatorCrossbowComponent>(uid, out var crossbow) ||
            crossbow.ReloadAt is not { } reloadAt)
            return TimeSpan.Zero;

        return TimeSpan.FromTicks(Math.Max(0, (reloadAt - _timing.CurTime).Ticks));
    }
}
