using Content.Shared._LP.Venator;
using Content.Shared._LP.Venator.Components;
using Content.Shared._LP.Venator.Systems;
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
using Robust.Shared.Physics.Events;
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
    private static readonly ProtoId<DamageTypePrototype> HolyDamageType = "Holy";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private GunSystem _guns = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private VenatorSystem _venator = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VenatorCrossbowComponent, AmmoShotEvent>(OnAmmoShot);
        SubscribeLocalEvent<VenatorCrossbowComponent, AttemptShootEvent>(OnAttemptShoot);
        SubscribeLocalEvent<VenatorBlessedStakeComponent, ProjectileHitEvent>(OnBlessedStakeHit);
        SubscribeLocalEvent<VenatorStakeComponent, ProjectileHitEvent>(OnStakeHit);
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
                _guns.RefillBallisticAmmo((uid, ammo));
        }
    }

    private void OnAmmoShot(Entity<VenatorCrossbowComponent> ent, ref AmmoShotEvent args)
    {
        if (args.FiredProjectiles.Count == 0)
            return;

        if (args.Shooter is { } shooter)
        {
            ent.Comp.LastShooter = shooter;
            ent.Comp.LastShotAt = _timing.CurTime;
        }

        TryCompleteReload(ent.Owner);
        if (!TryFireStake(ent.Owner, out _, out _))
            return;

        foreach (var projectileUid in args.FiredProjectiles)
        {
            var stake = EnsureComp<VenatorStakeComponent>(projectileUid);
            stake.Weapon = ent.Owner;
        }

        var empowered = false;
        var blessed = false;
        if (TryComp<VenatorComponent>(ent.Owner, out var venator) &&
            venator.IraDominiLoaded &&
            venator.IraDominiStakesRemaining > 0)
        {
            empowered = true;
            blessed = venator.IraDominiStakesRemaining == 1;
            venator.IraDominiStakesRemaining--;
            venator.IraDominiStakeIndex++;
            venator.IraDominiBlessed = blessed;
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
            if (upgraded.UnlockedUpgrades.Contains(VenatorUpgrade.IraDominiPiercing))
                blessedBonus += 65;
            blessAll = upgraded.UnlockedUpgrades.Contains(VenatorUpgrade.IraDominiExecution);
        }

        var piercing = _prototypes.Index(PiercingDamageType).ID;
        var holy = _prototypes.Index(HolyDamageType).ID;
        foreach (var projectileUid in args.FiredProjectiles)
        {
            if (!TryComp<ProjectileComponent>(projectileUid, out var projectile))
                continue;

            projectile.Damage.DamageDict[piercing] =
                projectile.Damage.DamageDict.GetValueOrDefault(piercing) + FixedPoint2.New(bonusDamage);
            if (blessed || blessAll)
            {
                projectile.Damage.DamageDict[holy] =
                    projectile.Damage.DamageDict.GetValueOrDefault(holy) + FixedPoint2.New(blessedBonus);
                AddComp<VenatorBlessedStakeComponent>(projectileUid);
            }
            Dirty(projectileUid, projectile);
        }
    }

    private void OnStakeHit(Entity<VenatorStakeComponent> ent, ref ProjectileHitEvent args)
    {
        if (ent.Comp.KillAwarded ||
            !TryComp<MobStateComponent>(args.Target, out var mob) ||
            mob.CurrentState != MobState.Alive ||
            !TryComp<DamageableComponent>(args.Target, out var damageable) ||
            !_thresholds.TryGetThresholdForState(args.Target, MobState.Dead, out var maximumHealth) ||
            maximumHealth is null ||
            maximumHealth.Value <= FixedPoint2.Zero)
            return;

        var projectedDamage = _damageable.GetTotalDamage((args.Target, damageable)) + args.Damage.GetTotal();
        var lethalThreshold = maximumHealth.Value;
        if (HasComp<VenatorBlessedStakeComponent>(ent.Owner))
            lethalThreshold *= FixedPoint2.New(0.92);

        if (projectedDamage < lethalThreshold ||
            !TryComp<VenatorComponent>(ent.Comp.Weapon, out var venator))
            return;

        ent.Comp.KillAwarded = true;
        venator.ProgressionKills++;
        venator.UpgradePoints = Math.Min(venator.UpgradePoints + 1, 9);
        var rank = venator.ProgressionKills >= 15 ? 3 :
            venator.ProgressionKills >= 8 ? 2 :
            venator.ProgressionKills >= 3 ? 1 : 0;
        if (rank > venator.UpgradeLevel)
            _venator.SetUpgradeLevel(ent.Comp.Weapon, rank);
        Dirty(ent.Comp.Weapon, venator);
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
        // pure Holy-damage packet equal to 8% of maximum health.
        var projectedDamage = _damageable.GetTotalDamage((args.Target, damageable)) + args.Damage.GetTotal();
        var executeThreshold = maximumHealth.Value * FixedPoint2.New(0.92);
        if (projectedDamage < executeThreshold)
            return;

        var holy = _prototypes.Index(HolyDamageType).ID;
        var executeDamage = maximumHealth.Value * FixedPoint2.New(0.08);
        args.Damage.DamageDict[holy] =
            args.Damage.DamageDict.GetValueOrDefault(holy) + executeDamage;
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
