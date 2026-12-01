using Content.Shared.Explosion.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Physics.Events;
using Content.Shared.Stunnable;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._LP.Weapons;

/// <summary>
/// Server-side resolution for Venator's grenade and snap trap.
/// Spawn entities carrying the matching components from their action handlers.
/// </summary>
public sealed class VenatorFieldAbilitySystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedExplosionSystem _explosions = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VenatorGrenadeComponent, MapInitEvent>(OnGrenadeMapInit);
        SubscribeLocalEvent<VenatorSnapTrapComponent, MapInitEvent>(OnTrapMapInit);
        SubscribeLocalEvent<VenatorSnapTrapComponent, StartCollideEvent>(OnTrapCollide);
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

    private void OnTrapCollide(Entity<VenatorSnapTrapComponent> ent, ref StartCollideEvent args)
    {
        if (ent.Comp.Consumed || _timing.CurTime < ent.Comp.ArmedAt || args.OtherEntity == ent.Owner || args.OtherEntity == ent.Comp.Placer)
            return;

        if (!TryComp<MobStateComponent>(args.OtherEntity, out var mob) || mob.CurrentState != MobState.Alive)
            return;

        ent.Comp.Consumed = true;
        var holy = _prototypes.Index<DamageTypePrototype>("Holy");
        _damageable.TryChangeDamage(args.OtherEntity,
            new DamageSpecifier(holy, FixedPoint2.New(ent.Comp.Damage)), origin: ent.Comp.Placer);
        _stun.TryAddStunDuration(args.OtherEntity, ent.Comp.RootDuration);
        var revealed = EnsureComp<VenatorRevealedComponent>(args.OtherEntity);
        revealed.ExpiresAt = _timing.CurTime + ent.Comp.RevealDuration;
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

            _explosions.QueueExplosion(
                uid,
                grenade.ExplosionType,
                grenade.Intensity,
                grenade.Slope,
                grenade.MaxTileIntensity,
                user: null,
                addLog: false);

            // Lingering Consecration leaves a second, weaker blast at the grenade's
            // detonation point after the initial explosion.
            if (grenade.Lingering && !grenade.Detonated)
            {
                grenade.Detonated = true;
                grenade.Intensity *= 0.55f;
                grenade.DetonateAt = now + TimeSpan.FromSeconds(2);
                continue;
            }

            QueueDel(uid);
        }

        var revealedTargets = EntityQueryEnumerator<VenatorRevealedComponent>();
        while (revealedTargets.MoveNext(out var targetUid, out var revealed))
        {
            if (now >= revealed.ExpiresAt)
                RemComp<VenatorRevealedComponent>(targetUid);
        }

        var traps = EntityQueryEnumerator<VenatorSnapTrapComponent>();
        while (traps.MoveNext(out var uid, out var trap))
        {
            if (now >= trap.ExpiresAt)
                QueueDel(uid);
        }
    }
}
