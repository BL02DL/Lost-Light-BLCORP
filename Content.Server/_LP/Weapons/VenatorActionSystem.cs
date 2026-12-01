using Content.Shared._LP.Venator;
using Content.Shared._LP.Venator.Events;
using Content.Shared._LP.Venator.Components;
using Content.Shared._LP.Venator.Systems;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Prototypes;

namespace Content.Server._LP.Weapons;

/// <summary>Resolves the three targeted Venator abilities on the server.</summary>
public sealed class VenatorActionSystem : EntitySystem
{
    [Dependency] private readonly VenatorSystem _venator = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VenatorGrenadeActionEvent>(OnGrenade);
        SubscribeLocalEvent<VenatorSnapTrapActionEvent>(OnSnapTrap);
        SubscribeLocalEvent<VenatorGutshotActionEvent>(OnGutshot);
        SubscribeLocalEvent<VenatorIraDominiActionEvent>(OnIraDomini);
    }

    private void OnGrenade(VenatorGrenadeActionEvent args)
    {
        if (!TryConsume(args, VenatorAbility.ConsecratingGrenade))
            return;

        var grenade = Spawn("VenatorConsecratingGrenade", Transform(args.Performer).Coordinates);
        if (Transform(args.Action.Owner).ParentUid is { } weapon &&
            TryComp<VenatorComponent>(weapon, out var venator) &&
            TryComp<VenatorGrenadeComponent>(grenade, out var grenadeComp))
        {
            if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.ConsecratingBlast))
                grenadeComp.Intensity += 10f;

            grenadeComp.Lingering = venator.UnlockedUpgrades.Contains(VenatorUpgrade.LingeringConsecration);
        }

        _throwing.TryThrow(grenade, args.Target, baseThrowSpeed: 12f, user: args.Performer, pushbackRatio: 0f);
    }

    private void OnSnapTrap(VenatorSnapTrapActionEvent args)
    {
        if (!TryConsume(args, VenatorAbility.HexLinedSnapTrap))
            return;

        var trap = Spawn("VenatorHexLinedSnapTrap", args.Target);
        if (TryComp<VenatorSnapTrapComponent>(trap, out var trapComp))
            trapComp.Placer = args.Performer;
    }

    private void OnGutshot(VenatorGutshotActionEvent args)
    {
        if (!TryComp<MobStateComponent>(args.Target, out var mob) || mob.CurrentState != Content.Shared.Mobs.MobState.Alive)
            return;

        if (!TryConsume(args, VenatorAbility.Gutshot))
            return;

        var upgrade = 0;
        var impactBonus = 0;
        var wallPinBonus = 0d;
        if (Transform(args.Action.Owner).ParentUid is { } weapon && TryComp<VenatorComponent>(weapon, out var venator))
        {
            upgrade = venator.UpgradeLevel;
            if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.GutshotImpact))
                impactBonus = 15;
            if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.WallPin))
                wallPinBonus = 1.0;
        }

        var piercing = _prototypes.Index<DamageTypePrototype>("Piercing");
        var damage = new DamageSpecifier(piercing, FixedPoint2.New(32 + upgrade * 5 + impactBonus));
        _damageable.TryChangeDamage(args.Target, damage, origin: args.Performer);
        _stun.TryAddStunDuration(args.Target, TimeSpan.FromSeconds(0.35 + upgrade * 0.1 + wallPinBonus));
    }

    private void OnIraDomini(VenatorIraDominiActionEvent args)
    {
        if (!TryConsume(args, VenatorAbility.IraDomini))
            return;

        if (Transform(args.Action.Owner).ParentUid is not { } weapon ||
            !TryComp<VenatorComponent>(weapon, out var venator))
            return;

        venator.IraDominiCharges = 3;
        venator.IraDominiLoaded = true;
        venator.IraDominiBlessed = false;
        venator.IraDominiStakeIndex = 0;
        Dirty(weapon, venator);
    }

    private bool TryConsume(BaseActionEvent args, VenatorAbility ability)
    {
        if (Transform(args.Action.Owner).ParentUid is not { } weapon)
            return false;

        return _venator.TryBeginAbility(weapon, ability);
    }
}
