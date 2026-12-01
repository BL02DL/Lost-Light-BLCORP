using Content.Shared._LP.Venator;
using Content.Shared._LP.Venator.Events;
using Content.Shared._LP.Venator.Components;
using Content.Shared._LP.Venator.Systems;
using Content.Shared.Actions;
using Content.Shared.Examine;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Localization;
using Content.Shared.FixedPoint;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Projectiles;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Server.Weapons.Ranged.Systems;
using Content.Server.Hands.Systems;
using Content.Shared.Hands.Components;
using Robust.Shared.Timing;
using Robust.Shared.Map;
using Robust.Shared.Physics.Events;
using System.Linq;
using System.Numerics;
using Robust.Server.Audio;
using Robust.Shared.Audio;

namespace Content.Server._LP.Weapons;

/// <summary>Resolves Venator's server-authoritative weapon abilities.</summary>
public sealed partial class VenatorActionSystem : EntitySystem
{
    [Dependency] private VenatorSystem _venator = default!;
    [Dependency] private GunSystem _guns = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _uiSystem = default!;
    [Dependency] private AudioSystem _audio = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VenatorGrenadeActionEvent>(OnGrenade);
        SubscribeLocalEvent<VenatorSnapTrapActionEvent>(OnSnapTrap);
        SubscribeLocalEvent<VenatorGutshotActionEvent>(OnGutshot);
        SubscribeLocalEvent<VenatorGutshotShotgunComponent, AmmoShotEvent>(OnGutshotShot);
        SubscribeLocalEvent<VenatorGutshotPelletComponent, ProjectileHitEvent>(OnGutshotPelletHit);
        SubscribeLocalEvent<VenatorGutshotHitCooldownComponent, StartCollideEvent>(OnGutshotWallCollision);
        SubscribeLocalEvent<VenatorIraDominiActionEvent>(OnIraDomini);
        SubscribeLocalEvent<VenatorUpgradeMenuActionEvent>(OnUpgradeMenu);
        SubscribeLocalEvent<VenatorComponent, VenatorUpgradePurchaseMessage>(OnUpgradePurchase);
        SubscribeLocalEvent<VenatorBibleHealingEvent>(OnBibleHealing);
        SubscribeLocalEvent<VenatorComponent, ExaminedEvent>(OnExamineVenator);
    }

    private void OnBibleHealing(VenatorBibleHealingEvent args)
    {
        if (FindHeldVenator(args.Performer) is not { } weapon)
            return;

        _venator.GrantUpgradePoint(weapon);
        UpdateUpgradeUi(weapon);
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

        // Enforce a real-world trap cap, independent of the ability's regenerating charges.
        var limit = TryComp<VenatorComponent>(weapon.Value, out var venator) &&
                    venator.UnlockedUpgrades.Contains(VenatorUpgrade.SnapTrapCapacity) ? 3 : 2;
        var activeTraps = new List<(EntityUid Uid, TimeSpan PlacedAt)>();
        var traps = EntityQueryEnumerator<VenatorSnapTrapComponent>();
        while (traps.MoveNext(out var existingUid, out var existingTrap))
        {
            if (existingTrap.Weapon == weapon.Value && !existingTrap.Consumed)
                activeTraps.Add((existingUid, existingTrap.PlacedAt));
        }

        // If a legacy state or an upgrade change leaves us over capacity, remove
        // enough of the oldest traps to make room for the new one.
        var removeCount = Math.Max(0, activeTraps.Count - limit + 1);
        foreach (var oldTrap in activeTraps.OrderBy(x => x.PlacedAt).Take(removeCount))
        {
            if (TryComp<VenatorSnapTrapComponent>(oldTrap.Uid, out var oldTrapComp))
                oldTrapComp.Consumed = true;
            QueueDel(oldTrap.Uid);
        }

        var trap = Spawn("VenatorHexLinedSnapTrap", args.Target);
        if (TryComp<VenatorSnapTrapComponent>(trap, out var trapComp))
        {
            trapComp.Placer = args.Performer;
            trapComp.Weapon = weapon.Value;
            trapComp.PlacedAt = _timing.CurTime;
        }

        _audio.PlayPvs(new SoundPathSpecifier("/Audio/Items/snap.ogg"), trap);
        UpdateUpgradeUi(weapon.Value);
    }

    private void OnGutshot(VenatorGutshotActionEvent args)
    {
        var weapon = FindHeldVenator(args);
        if (weapon == null || !TryConsume(args, VenatorAbility.Gutshot))
            return;

        // Gutshot is a real, separate one-shell sawn-off shotgun. It uses the
        // normal gun/ammunition pipeline instead of applying scripted target damage.
        var shotgun = Spawn("VenatorGutshotShotgun", Transform(args.Performer).Coordinates);
        if (TryComp<VenatorGutshotShotgunComponent>(shotgun, out var shotgunComponent))
            shotgunComponent.Weapon = weapon.Value;

        // Put the dedicated sawed-off directly into an available hand. If the
        // performer has no free hand, it remains at their feet as a pickup.
        _hands.TryPickupAnyHand(args.Performer, shotgun, checkActionBlocker: false, animate: false);
    }

    private void OnGutshotShot(Entity<VenatorGutshotShotgunComponent> ent, ref AmmoShotEvent args)
    {
        if (args.FiredProjectiles.Count == 0)
            return;

        var hasImpactUpgrade = TryComp<VenatorComponent>(ent.Comp.Weapon, out var venator) &&
            venator.UnlockedUpgrades.Contains(VenatorUpgrade.GutshotImpact);

        foreach (var projectileUid in args.FiredProjectiles)
        {
            if (!TryComp<ProjectileComponent>(projectileUid, out var projectile))
                continue;

            if (hasImpactUpgrade)
            {
                foreach (var type in projectile.Damage.DamageDict.Keys.ToArray())
                    projectile.Damage.DamageDict[type] *= FixedPoint2.New(1.15);
            }

            // Always tag pellets so the baseline knockback and stagger work even
            // when the player has not purchased any Gutshot upgrades.
            var pellet = EnsureComp<VenatorGutshotPelletComponent>(projectileUid);
            pellet.Weapon = ent.Comp.Weapon;
            pellet.Shooter = args.Shooter;
            Dirty(projectileUid, projectile);
        }

        // One deed for a successfully fired Gutshot, independent of pellet count.
        _venator.GrantUpgradePoint(ent.Comp.Weapon);
        UpdateUpgradeUi(ent.Comp.Weapon);

        // Do not leave a spent cartridge inside the disposable one-shot weapon.
        if (TryComp<BallisticAmmoProviderComponent>(ent.Owner, out var provider))
        {
            foreach (var casing in provider.Container.ContainedEntities.ToArray())
                QueueDel(casing);
        }

        // The Gutshot is a single-use ability weapon: consume the spawned
        // sawed-off after its one loaded shell has been fired.
        QueueDel(ent.Owner);
    }

    private void OnGutshotPelletHit(Entity<VenatorGutshotPelletComponent> ent, ref ProjectileHitEvent args)
    {
        if (!TryComp<MobStateComponent>(args.Target, out var targetMob) ||
            targetMob.CurrentState != MobState.Alive ||
            !TryComp<VenatorComponent>(ent.Comp.Weapon, out var venator))
            return;

        if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.SnapTrapReveal) &&
            TryComp<VenatorRevealedComponent>(args.Target, out var revealed) &&
            _timing.CurTime < revealed.ExpiresAt)
        {
            foreach (var type in args.Damage.DamageDict.Keys.ToArray())
                args.Damage.DamageDict[type] *= FixedPoint2.New(1.3);
        }

        // A shotgun shell produces several pellets. Throttle control effects per
        // target so one shell cannot multiply its knockback and stun by pellet count.
        var hitControl = EnsureComp<VenatorGutshotHitCooldownComponent>(args.Target);
        if (ent.Comp.Shooter is { } shooter && Exists(shooter) &&
            _timing.CurTime >= hitControl.KnockbackReadyAt)
        {
            var shooterPosition = _transform.GetMapCoordinates(shooter);
            var targetPosition = _transform.GetMapCoordinates(args.Target);
            if (shooterPosition.MapId == targetPosition.MapId)
            {
                var direction = targetPosition.Position - shooterPosition.Position;
                if (direction.LengthSquared() > 0.001f)
                    _throwing.TryThrow(args.Target, Vector2.Normalize(direction),
                        baseThrowSpeed: 6f, user: shooter, pushbackRatio: 0f);
            }

            hitControl.KnockbackReadyAt = _timing.CurTime + TimeSpan.FromSeconds(0.4);
        }

        // A close-range blast briefly staggers a hit target. Only the first
        // pellet in a shell applies the baseline stagger.
        if (_timing.CurTime >= hitControl.StunReadyAt)
        {
            var stunDuration = TimeSpan.FromSeconds(0.35);
            _stun.TryAddStunDuration(args.Target, stunDuration);
            hitControl.StunReadyAt = _timing.CurTime + stunDuration;
        }

        // Wall Pin arms a short collision window. The extended stun is applied
        // only if the knockback actually drives the target into an anchored wall.
        if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.WallPin))
            hitControl.WallPinExpiresAt = _timing.CurTime + TimeSpan.FromSeconds(0.75);
    }

    private void OnGutshotWallCollision(Entity<VenatorGutshotHitCooldownComponent> ent, ref StartCollideEvent args)
    {
        if (ent.Comp.WallPinExpiresAt == TimeSpan.Zero ||
            _timing.CurTime > ent.Comp.WallPinExpiresAt ||
            !Transform(args.OtherEntity).Anchored ||
            !TryComp<MobStateComponent>(ent.Owner, out var mob) ||
            mob.CurrentState != MobState.Alive)
            return;

        _stun.TryKnockdown(ent.Owner, TimeSpan.FromSeconds(1), force: true);
        _audio.PlayPvs(new SoundPathSpecifier("/Audio/Effects/Footsteps/largethud.ogg"), ent.Owner);
        ent.Comp.WallPinExpiresAt = TimeSpan.Zero;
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
                _guns.SetBallisticUnspawned((weapon.Value, ammo), crossbow.ShotsPerLoad);
        }

        if (venator.UnlockedUpgrades.Contains(VenatorUpgrade.BlessedReload))
            venator.IraDominiReadyAt -= TimeSpan.FromSeconds(15);

        venator.IraDominiStakesRemaining = 3;
        venator.IraDominiLoaded = true;
        _audio.PlayPvs(new SoundPathSpecifier("/Audio/Effects/holy.ogg"), weapon.Value);
        venator.IraDominiExpiresAt = _timing.CurTime + TimeSpan.FromSeconds(15);
        args.Handled = true;
        args.Cooldown = venator.IraDominiReadyAt > _timing.CurTime
            ? venator.IraDominiReadyAt - _timing.CurTime
            : TimeSpan.Zero;
        Dirty(weapon.Value, venator);

        // Ira Domini is itself a weapon deed; award once per successful activation.
        _venator.GrantUpgradePoint(weapon.Value);
        UpdateUpgradeUi(weapon.Value);
    }

    private EntityUid? FindHeldVenator(BaseActionEvent args) => FindHeldVenator(args.Performer);

    private EntityUid? FindHeldVenator(EntityUid performer)
    {
        if (!TryComp<HandsComponent>(performer, out var hands))
            return null;

        // ItemActionGrant only exposes these abilities while the Venator is held.
        // Searching held items avoids reaching into ActionsComponent/ActionComponent
        // internals that are owned by the shared action systems.
        foreach (var item in _hands.EnumerateHeld((performer, hands)))
        {
            if (HasComp<VenatorCrossbowComponent>(item) && HasComp<VenatorComponent>(item))
                return item;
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

        var trapCount = CountActiveTraps(uid);
        var trapLimit = venator.UnlockedUpgrades.Contains(VenatorUpgrade.SnapTrapCapacity) ? 3 : 2;
        _uiSystem.SetUiState(uid, VenatorUiKey.Key, new VenatorUpgradeMenuState(
            venator.UpgradeLevel,
            venator.ProgressionGoodDeeds,
            venator.UpgradePoints,
            venator.UnlockedUpgrades.ToList(),
            trapCount,
            trapLimit));
    }

    private int CountActiveTraps(EntityUid weapon)
    {
        var count = 0;
        var query = EntityQueryEnumerator<VenatorSnapTrapComponent>();
        while (query.MoveNext(out _, out var trap))
        {
            if (trap.Weapon == weapon && !trap.Consumed)
                count++;
        }

        return count;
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
