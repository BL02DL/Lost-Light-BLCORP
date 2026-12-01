using Content.Shared._LP.Venator;
using Content.Shared._LP.Venator.Components;
using Robust.Shared.Timing;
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
using Robust.Shared.Physics.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Server._LP.Weapons;

/// <summary>
/// Server-authoritative magazine cycle for Ira Domini.
/// The third stake is marked blessed and begins the long reload.
/// </summary>
public sealed class VenatorCrossbowSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly GunSystem _guns = default!;
    [Dependency] private readonly MobThresholdSystem _thresholds = default!;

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
            args.Message = "venator-reloading";
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VenatorCrossbowComponent>();
        while (query.MoveNext(out var uid, out var crossbow))
        {
            if (crossbow.ReloadAt is not { } reloadAt || now < reloadAt)
                continue;

            crossbow.ShotsFired = 0;
            crossbow.ReloadAt = null;

            if (TryComp<BallisticAmmoProviderComponent>(uid, out var ammo))
                _guns.RefillBallisticAmmo((uid, ammo));
        }
    }

    private void OnAmmoShot(Entity<VenatorCrossbowComponent> ent, AmmoShotEvent args)
    {
        if (args.FiredProjectiles.Count == 0)
            return;

        TryCompleteReload(ent.Owner);
        if (!TryFireStake(ent.Owner, out _, out _))
            return;

        var empowered = false;
        var blessed = false;
        if (TryComp<VenatorComponent>(ent.Owner, out var venator) &&
            venator.IraDominiLoaded &&
            venator.IraDominiCharges > 0)
        {
            empowered = true;
            blessed = venator.IraDominiCharges == 1;
            venator.IraDominiCharges--;
            venator.IraDominiStakeIndex++;
            venator.IraDominiBlessed = blessed;
            if (venator.IraDominiCharges <= 0)
                venator.IraDominiLoaded = false;

            Dirty(ent.Owner, venator);
        }

        if (!empowered)
            return;

        var bonusDamage = 28;
        if (TryComp<VenatorComponent>(ent.Owner, out var upgraded) &&
            upgraded.UnlockedUpgrades.Contains(VenatorUpgrade.IraDominiPiercing))
            bonusDamage += 20;

        var piercing = _prototypes.Index<DamageTypePrototype>("Piercing").ID;
        foreach (var projectileUid in args.FiredProjectiles)
        {
            if (!TryComp<ProjectileComponent>(projectileUid, out var projectile))
                continue;

            projectile.Damage.DamageDict[piercing] =
                projectile.Damage.DamageDict.GetValueOrDefault(piercing) + FixedPoint2.New(bonusDamage);
            if (blessed)
                AddComp<VenatorBlessedStakeComponent>(projectileUid);
            Dirty(projectileUid, projectile);
        }
    }

    private void OnBlessedStakeHit(Entity<VenatorBlessedStakeComponent> ent, ref ProjectileHitEvent args)
    {
        if (!HasComp<MobStateComponent>(args.Target) ||
            !_thresholds.TryGetThresholdForState(args.Target, MobState.Critical, out var criticalThreshold) ||
            criticalThreshold is null)
            return;

        var executionThreshold = criticalThreshold.Value;
        var executionDamage = 100;
        if (TryComp<ProjectileComponent>(ent.Owner, out var projectile) &&
            projectile.Weapon is { } weapon &&
            TryComp<VenatorComponent>(weapon, out var venator) &&
            venator.UnlockedUpgrades.Contains(VenatorUpgrade.IraDominiExecution))
        {
            executionDamage = 160;
        }

        // ProjectileHitEvent is raised before the normal projectile damage is applied.
        // Include that pending hit when checking whether the blessed stake crosses the critical threshold.
        if (!TryComp<DamageableComponent>(args.Target, out var damageable))
            return;

        var projectedDamage = _damageable.GetTotalDamage((args.Target, damageable)) + args.Damage.GetTotal();
        if (projectedDamage < executionThreshold)
            return;

        var piercing = _prototypes.Index<DamageTypePrototype>("Piercing").ID;
        args.Damage.DamageDict[piercing] =
            args.Damage.DamageDict.GetValueOrDefault(piercing) + FixedPoint2.New(executionDamage);
    }

    /// <summary>
    /// Records one successful ballistic shot. Returns its zero-based magazine index and whether
    /// the fired projectile should receive the blessed-stake finisher.
    /// </summary>
    public bool TryFireStake(EntityUid uid, out int stakeIndex, out bool blessed)
    {
        stakeIndex = -1;
        blessed = false;

        if (!TryComp<VenatorCrossbowComponent>(uid, out var crossbow))
            return false;

        var now = _timing.CurTime;
        if (crossbow.ReloadAt is { } reloadAt && now < reloadAt)
            return false;

        if (crossbow.ShotsFired >= crossbow.ShotsPerLoad)
            return false;

        stakeIndex = crossbow.ShotsFired;
        crossbow.ShotsFired++;
        blessed = false;

        if (blessed)
        {
            var reloadSeconds = crossbow.ReloadCooldown;
            if (TryComp<VenatorComponent>(uid, out var venator) &&
                venator.UnlockedUpgrades.Contains(VenatorUpgrade.BlessedReload))
                reloadSeconds *= 0.75f;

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
