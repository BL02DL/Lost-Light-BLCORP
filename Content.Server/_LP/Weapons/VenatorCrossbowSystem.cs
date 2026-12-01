using Content.Shared._LP.Venator.Components;
using Robust.Shared.Timing;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Projectiles;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs;
using Robust.Shared.Physics.Events;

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

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VenatorCrossbowComponent, AmmoShotEvent>(OnAmmoShot);
        SubscribeLocalEvent<VenatorBlessedStakeComponent, ProjectileHitEvent>(OnBlessedStakeHit);
    }

    private void OnAmmoShot(Entity<VenatorCrossbowComponent> ent, AmmoShotEvent args)
    {
        TryCompleteReload(ent.Owner);
        if (!TryFireStake(ent.Owner, out _, out var blessed) || !blessed)
            return;

        var piercing = _prototypes.Index<DamageTypePrototype>("Piercing").ID;
        foreach (var projectileUid in args.FiredProjectiles)
        {
            if (!TryComp<ProjectileComponent>(projectileUid, out var projectile))
                continue;

            projectile.Damage.DamageDict[piercing] =
                projectile.Damage.DamageDict.GetValueOrDefault(piercing) + FixedPoint2.New(28);
            AddComp<VenatorBlessedStakeComponent>(projectileUid);
            Dirty(projectileUid, projectile);
        }
    }


    private void OnBlessedStakeHit(Entity<VenatorBlessedStakeComponent> ent, ref ProjectileHitEvent args)
    {
        if (!TryComp<MobStateComponent>(args.Target, out var mob) || mob.CurrentState != MobState.Critical)
            return;

        var piercing = _prototypes.Index<DamageTypePrototype>("Piercing");
        var execution = new DamageSpecifier(piercing, FixedPoint2.New(100));
        _damageable.TryChangeDamage(args.Target, execution, origin: ent.Comp.Placer);
    }

    /// <summary>
    /// Attempts to consume one stake. Returns its zero-based index and whether it is blessed.
    /// The caller is responsible for spawning the projectile and applying hit effects.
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
        blessed = crossbow.ShotsFired == crossbow.ShotsPerLoad;

        if (blessed)
            crossbow.ReloadAt = now + TimeSpan.FromSeconds(crossbow.ReloadCooldown);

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
