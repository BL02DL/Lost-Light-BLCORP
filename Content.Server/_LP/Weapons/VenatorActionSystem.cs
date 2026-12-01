using Content.Shared._LP.Venator;
using Content.Shared._LP.Venator.Events;
using Content.Shared._LP.Venator.Components;
using Content.Shared._LP.Venator.Systems;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Examine;
using Content.Shared.UserInterface;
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
using System.Linq;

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
    [Dependency] private UserInterfaceSystem _uiSystem = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VenatorGrenadeActionEvent>(OnGrenade);
        SubscribeLocalEvent<VenatorSnapTrapActionEvent>(OnSnapTrap);
        SubscribeLocalEvent<VenatorGutshotActionEvent>(OnGutshot);
        SubscribeLocalEvent<VenatorIraDominiActionEvent>(OnIraDomini);
        SubscribeLocalEvent<VenatorUpgradeMenuActionEvent>(OnUpgradeMenu);
        SubscribeLocalEvent<VenatorComponent, VenatorUpgradePurchaseMessage>(OnUpgradePurchase);
        SubscribeLocalEvent<VenatorBibleHealingEvent>(OnBibleHealing);
        SubscribeLocalEvent<VenatorComponent, ExaminedEvent>(OnExamineVenator);
    }

    private void OnBibleHealing(VenatorBibleHealingEvent args)
    {
        var weapon = FindHeldVenator(args.Performer);
        if (weapon != null)
        {
            _venator.GrantUpgradePoint(weapon.Value);
            UpdateUpgradeUi(weapon.Value);
        }
    }

    private void OnExamineVenator(Entity<VenatorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("venator-examine-progression",
            ("rank", ent.Comp.UpgradeLevel),
            ("deeds", ent.Comp.ProgressionGoodDeeds),
            ("points", ent.Comp.UpgradePoints)));
    }

    private void OnGrenade(VenatorGrenadeActionEvent args)
    {
        var weapon = FindHeldVenator(args);
        if (weapon == null || !TryConsume(args, VenatorAbility.ConsecratingGrenade))
            return;

        var grenade = Spawn("VenatorConsecratingGrenade", Transform(args.Performer).Coordinates);
        if (TryComp<VenatorComponent>(weapon.Value, out var venator) &&
            TryComp<VenatorGrenadeComponent>(grenade, out var grenadeComp))
        {
            if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.ConsecratingBlast))
                grenadeComp.Intensity += 10f;

            grenadeComp.Thrower = args.Performer;
            grenadeComp.Weapon = weapon.Value;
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
        var weapon = FindHeldVenator(args);
        if (weapon == null || !TryConsume(args, VenatorAbility.HexLinedSnapTrap))
            return;

        var trap = Spawn("VenatorHexLinedSnapTrap", args.Target);
        if (TryComp<VenatorSnapTrapComponent>(trap, out var trapComp))
        {
            trapComp.Placer = args.Performer;
            trapComp.Weapon = weapon.Value;
        }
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
        var weapon = FindHeldVenator(args);
        if (weapon != null && TryComp<VenatorComponent>(weapon.Value, out var venator))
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
        var weapon = FindHeldVenator(args);
        if (weapon == null || !TryComp<VenatorComponent>(weapon.Value, out var venator) ||
            !TryConsume(args, VenatorAbility.IraDomini))
            return;

        if (TryComp<VenatorCrossbowComponent>(weapon.Value, out var crossbow))
        {
            crossbow.ShotsFired = 0;
            crossbow.ReloadAt = null;
            if (TryComp<BallisticAmmoProviderComponent>(weapon.Value, out var ammo))
                _guns.RefillBallisticAmmo((weapon.Value, ammo));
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
        Dirty(weapon.Value, venator);
    }

    private EntityUid? FindHeldVenator(BaseActionEvent args)
    {
        if (args.Action.Comp.Container is { } provider && HasComp<VenatorCrossbowComponent>(provider))
            return provider;

        return FindHeldVenator(args.Performer);
    }

    private EntityUid? FindHeldVenator(EntityUid performer)
    {
        // The ActionsComponent contains actions granted by currently held items.
        // Their ActionComponent.Container points back to the granting item.
        if (TryComp<ActionsComponent>(performer, out var actions))
        {
            foreach (var actionUid in actions.Actions)
            {
                if (!TryComp<ActionComponent>(actionUid, out var action) ||
                    action.Container is not { } provider ||
                    !HasComp<VenatorCrossbowComponent>(provider) ||
                    !HasComp<VenatorComponent>(provider))
                    continue;

                return provider;
            }
        }

        // Fallback for hand layouts where the item is parented directly to the user.
        foreach (var child in Transform(performer).ChildEntities)
        {
            if (HasComp<VenatorCrossbowComponent>(child) && HasComp<VenatorComponent>(child))
                return child;
        }

        return null;
    }

    private void OnUpgradeMenu(VenatorUpgradeMenuActionEvent args)
    {
        var weapon = FindHeldVenator(args);
        if (weapon == null || !_uiSystem.TryOpenUi(weapon.Value, VenatorUiKey.Key, args.Performer))
            return;

        UpdateUpgradeUi(weapon.Value);
        args.Handled = true;
    }

    private void OnUpgradePurchase(EntityUid uid, VenatorComponent component, VenatorUpgradePurchaseMessage args)
    {
        _venator.TryPurchaseUpgrade(uid, args.Upgrade);
        UpdateUpgradeUi(uid);
    }

    private void UpdateUpgradeUi(EntityUid uid)
    {
        if (!TryComp<VenatorComponent>(uid, out var venator) ||
            !_uiSystem.HasUi(uid, VenatorUiKey.Key))
            return;

        _uiSystem.SetUiState(uid, VenatorUiKey.Key, new VenatorUpgradeMenuState(
            venator.UpgradeLevel,
            venator.ProgressionGoodDeeds,
            venator.UpgradePoints,
            venator.UnlockedUpgrades.ToList()));
    }

    private bool TryConsume(BaseActionEvent args, VenatorAbility ability)
    {
        var weapon = FindHeldVenator(args);
        if (weapon == null || !_venator.TryBeginAbility(weapon.Value, ability) ||
            !TryComp<VenatorComponent>(weapon.Value, out var venator))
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
