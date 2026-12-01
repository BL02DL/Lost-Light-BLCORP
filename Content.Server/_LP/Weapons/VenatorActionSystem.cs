using Content.Shared._LP.Venator;
using Content.Shared._LP.Venator.Events;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Explosion.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Stunnable;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._LP.Weapons;

/// <summary>Resolves the three targeted Venator abilities on the server.</summary>
public sealed class VenatorActionSystem : EntitySystem
{
    [Dependency] private readonly VenatorSystem _venator = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VenatorGrenadeActionEvent>(OnGrenade);
        SubscribeLocalEvent<VenatorSnapTrapActionEvent>(OnSnapTrap);
        SubscribeLocalEvent<VenatorGutshotActionEvent>(OnGutshot);
    }

    private void OnGrenade(VenatorGrenadeActionEvent args)
    {
        if (!TryConsume(args, VenatorAbility.ConsecratingGrenade))
            return;

        Spawn("VenatorConsecratingGrenade", args.Target);
    }

    private void OnSnapTrap(VenatorSnapTrapActionEvent args)
    {
        if (!TryConsume(args, VenatorAbility.HexLinedSnapTrap))
            return;

        Spawn("VenatorHexLinedSnapTrap", args.Target);
    }

    private void OnGutshot(VenatorGutshotActionEvent args)
    {
        if (!TryConsume(args, VenatorAbility.Gutshot))
            return;

        if (!HasComp<MobStateComponent>(args.Target))
            return;

        var piercing = _prototypes.Index<DamageTypePrototype>("Piercing");
        var damage = new DamageSpecifier(piercing, FixedPoint2.New(32));
        _damageable.TryChangeDamage(args.Target, damage, origin: args.Performer);
        _stun.TryAddStunDuration(args.Target, TimeSpan.FromSeconds(0.35));
    }

    private bool TryConsume(BaseActionEvent args, VenatorAbility ability)
    {
        if (args.Action.Comp.Container is not { } weapon)
            return false;

        return _venator.TryBeginAbility(weapon, ability);
    }
}
