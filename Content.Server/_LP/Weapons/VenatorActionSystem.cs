using Content.Shared._LP.Venator;
using Content.Shared._LP.Venator.Events;
using Content.Shared._LP.Venator.Components;
using Content.Shared._LP.Venator.Systems;
using Content.Shared.Actions;
using Content.Shared.Examine;
using Content.Shared.Verbs;
using Robust.Shared.Localization;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Components;
using Content.Server.Weapons.Ranged.Systems;
using Robust.Shared.Timing;
using Robust.Shared.Prototypes;
using System.Numerics;

namespace Content.Server._LP.Weapons;

/// <summary>Resolves the three targeted Venator abilities on the server.</summary>
public sealed partial class VenatorActionSystem : EntitySystem
{
    private static readonly ProtoId<DamageTypePrototype> PiercingDamageType = "Piercing";

    [Dependency] private VenatorSystem _venator = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private GunSystem _guns = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VenatorGrenadeActionEvent>(OnGrenade);
        SubscribeLocalEvent<VenatorSnapTrapActionEvent>(OnSnapTrap);
        SubscribeLocalEvent<VenatorGutshotActionEvent>(OnGutshot);
        SubscribeLocalEvent<VenatorIraDominiActionEvent>(OnIraDomini);
        SubscribeLocalEvent<VenatorComponent, GetVerbsEvent<AlternativeVerb>>(OnGetUpgradeVerbs);
        SubscribeLocalEvent<VenatorComponent, ExaminedEvent>(OnExamineVenator);
    }

    private void OnExamineVenator(Entity<VenatorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("venator-examine-progression",
            ("rank", ent.Comp.UpgradeLevel),
            ("kills", ent.Comp.ProgressionKills),
            ("points", ent.Comp.UpgradePoints)));
    }

    private void OnGetUpgradeVerbs(Entity<VenatorComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || ent.Comp.UpgradePoints <= 0)
            return;

        var upgrades = new[]
        {
            VenatorUpgrade.ConsecratingBlast,
            VenatorUpgrade.GutshotImpact,
            VenatorUpgrade.LingeringConsecration,
            VenatorUpgrade.WallPin,
            VenatorUpgrade.SnapTrapReveal,
            VenatorUpgrade.IraDominiPiercing,
            VenatorUpgrade.BlessedReload,
            VenatorUpgrade.SnapTrapCapacity,
            VenatorUpgrade.IraDominiExecution,
        };

        foreach (var upgrade in upgrades)
        {
            if (ent.Comp.UnlockedUpgrades.Contains(upgrade))
                continue;

            var requiredRank = upgrade switch
            {
                VenatorUpgrade.ConsecratingBlast or VenatorUpgrade.GutshotImpact => 1,
                VenatorUpgrade.LingeringConsecration or VenatorUpgrade.WallPin or
                    VenatorUpgrade.SnapTrapReveal or VenatorUpgrade.IraDominiPiercing or
                    VenatorUpgrade.BlessedReload => 2,
                _ => 3,
            };

            if (ent.Comp.UpgradeLevel < requiredRank)
                continue;

            var upgradeName = Loc.GetString($"venator-upgrade-{upgrade.ToString().ToLowerInvariant()}");
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("venator-upgrade-purchase", ("upgrade", upgradeName), ("points", ent.Comp.UpgradePoints)),
                Priority = 10,
                Act = () => _venator.TryPurchaseUpgrade(ent.Owner, upgrade),
            });
        }
    }

    private void OnGrenade(VenatorGrenadeActionEvent args)
    {
        if (Transform(args.Action.Owner).ParentUid is { } sourceWeapon &&
            TryComp<VenatorComponent>(sourceWeapon, out var activeVenator) && activeVenator.IraDominiLoaded)
            return;

        if (!TryConsume(args, VenatorAbility.ConsecratingGrenade))
            return;

        var grenade = Spawn("VenatorConsecratingGrenade", Transform(args.Performer).Coordinates);
        if (Transform(args.Action.Owner).ParentUid is { } weapon &&
            TryComp<VenatorComponent>(weapon, out var venator) &&
            TryComp<VenatorGrenadeComponent>(grenade, out var grenadeComp))
        {
            if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.ConsecratingBlast))
                grenadeComp.Intensity += 10f;

            grenadeComp.Thrower = args.Performer;
            if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.LingeringConsecration))
            {
                grenadeComp.BurnRadius += 1.5f;
                grenadeComp.BurnDuration += TimeSpan.FromSeconds(1);
            }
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

        var impactBonus = 0;
        var wallPinBonus = 0d;
        var revealedBonus = false;
        if (Transform(args.Action.Owner).ParentUid is { } weapon && TryComp<VenatorComponent>(weapon, out var venator))
        {
            if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.GutshotImpact))
                impactBonus = 15;
            if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.WallPin))
                wallPinBonus = 1.0;
            revealedBonus = venator.UnlockedUpgrades.Contains(VenatorUpgrade.SnapTrapReveal) &&
                            TryComp<VenatorRevealedComponent>(args.Target, out var revealed) &&
                            _timing.CurTime < revealed.ExpiresAt;
        }

        var piercing = _prototypes.Index(PiercingDamageType);
        var damageAmount = 60 + impactBonus;
        if (revealedBonus)
            damageAmount = (int) (damageAmount * 1.3f);
        var damage = new DamageSpecifier(piercing, FixedPoint2.New(damageAmount));
        _damageable.TryChangeDamage(args.Target, damage, origin: args.Performer);
        var direction = Transform(args.Target).Coordinates.Position - Transform(args.Performer).Coordinates.Position;
        if (direction.LengthSquared() > 0.001f)
            _throwing.TryThrow(args.Target, Vector2.Normalize(direction), baseThrowSpeed: 7f, user: args.Performer, pushbackRatio: 0f);
        _stun.TryAddStunDuration(args.Target, TimeSpan.FromSeconds(0.35 + wallPinBonus));
    }

    private void OnIraDomini(VenatorIraDominiActionEvent args)
    {
        if (Transform(args.Action.Owner).ParentUid is not { } weapon ||
            !TryComp<VenatorComponent>(weapon, out var venator) ||
            !TryConsume(args, VenatorAbility.IraDomini))
            return;

        if (TryComp<VenatorCrossbowComponent>(weapon, out var crossbow))
        {
            crossbow.ShotsFired = 0;
            crossbow.ReloadAt = null;
            if (TryComp<BallisticAmmoProviderComponent>(weapon, out var ammo))
                _guns.RefillBallisticAmmo((weapon, ammo));
        }

        if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.BlessedReload))
            venator.IraDominiReadyAt -= TimeSpan.FromSeconds(15);

        venator.IraDominiStakesRemaining = 3;
        venator.IraDominiLoaded = true;
        venator.IraDominiBlessed = false;
        venator.IraDominiStakeIndex = 0;
        venator.IraDominiExpiresAt = _timing.CurTime + TimeSpan.FromSeconds(15);
        args.Handled = true;
        args.Cooldown = venator.IraDominiReadyAt > _timing.CurTime
            ? venator.IraDominiReadyAt - _timing.CurTime
            : TimeSpan.Zero;
        Dirty(weapon, venator);
    }

    private bool TryConsume(BaseActionEvent args, VenatorAbility ability)
    {
        var weapon = Transform(args.Action.Owner).ParentUid;
        if (!_venator.TryBeginAbility(weapon, ability) ||
            !TryComp<VenatorComponent>(weapon, out var venator))
            return false;

        var (charges, readyAt) = ability switch
        {
            VenatorAbility.ConsecratingGrenade => (venator.ConsecratingGrenadeCharges, venator.ConsecratingGrenadeReadyAt),
            VenatorAbility.Gutshot => (venator.GutshotCharges, venator.GutshotReadyAt),
            VenatorAbility.HexLinedSnapTrap => (venator.SnapTrapCharges, venator.SnapTrapReadyAt),
            VenatorAbility.IraDomini => (venator.IraDominiCharges, venator.IraDominiReadyAt),
            _ => (0, TimeSpan.Zero),
        };

        args.Handled = true;
        var remainingCooldown = readyAt - _timing.CurTime;
        args.Cooldown = charges > 0 || remainingCooldown <= TimeSpan.Zero
            ? TimeSpan.Zero
            : remainingCooldown;
        return true;
    }
}
