using Content.Shared._LP.Venator;
using Content.Shared._LP.Venator.Components;
using Robust.Shared.Timing;

namespace Content.Shared._LP.Venator.Systems;

/// <summary>
/// Shared cooldown and progression rules for Venator.
/// Call activation from the authoritative server input/action handler.
/// </summary>
public sealed class VenatorSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VenatorComponent>();
        while (query.MoveNext(out var uid, out var venator))
        {
            var changed = false;
            changed |= RegenerateCharge(ref venator.ConsecratingGrenadeCharges,
                ref venator.ConsecratingGrenadeReadyAt, GetMaxCharges(VenatorAbility.ConsecratingGrenade, venator.UpgradeLevel),
                GetCooldown(VenatorAbility.ConsecratingGrenade, venator.UpgradeLevel), now);
            changed |= RegenerateCharge(ref venator.GutshotCharges,
                ref venator.GutshotReadyAt, GetMaxCharges(VenatorAbility.Gutshot, venator.UpgradeLevel),
                GetCooldown(VenatorAbility.Gutshot, venator.UpgradeLevel), now);
            var trapMaximum = GetMaxCharges(VenatorAbility.HexLinedSnapTrap, venator.UpgradeLevel) +
                              (venator.UnlockedUpgrades.Contains(VenatorUpgrade.SnapTrapCapacity) ? 1 : 0);
            changed |= RegenerateCharge(ref venator.SnapTrapCharges,
                ref venator.SnapTrapReadyAt, trapMaximum,
                GetCooldown(VenatorAbility.HexLinedSnapTrap, venator.UpgradeLevel), now);
            changed |= RegenerateCharge(ref venator.IraDominiCharges,
                ref venator.IraDominiReadyAt, GetMaxCharges(VenatorAbility.IraDomini, venator.UpgradeLevel),
                GetCooldown(VenatorAbility.IraDomini, venator.UpgradeLevel), now);

            if (changed)
                Dirty(uid, venator);
        }
    }

    private static bool RegenerateCharge(ref int charges, ref TimeSpan readyAt, int maximum,
        TimeSpan cooldown, TimeSpan now)
    {
        if (charges >= maximum || readyAt == TimeSpan.Zero || now < readyAt)
            return false;

        charges++;
        readyAt = charges >= maximum ? TimeSpan.Zero : readyAt + cooldown;
        return true;
    }

    /// <summary>
    /// Checks and starts an ability cooldown. Returns false while the ability is unavailable.
    /// This deliberately does not spawn projectiles or apply status effects; those belong
    /// in the server-side ability implementation.
    /// </summary>
    public bool TryBeginAbility(EntityUid uid, VenatorAbility ability)
    {
        if (!TryComp<VenatorComponent>(uid, out var venator))
            return false;

        var now = _timing.CurTime;
        switch (ability)
        {
            case VenatorAbility.ConsecratingGrenade:
                if (!TryConsumeCharge(ability, venator.UpgradeLevel, now,
                        ref venator.ConsecratingGrenadeCharges, ref venator.ConsecratingGrenadeReadyAt))
                    return false;
                break;

            case VenatorAbility.Gutshot:
                if (!TryConsumeCharge(ability, venator.UpgradeLevel, now,
                        ref venator.GutshotCharges, ref venator.GutshotReadyAt))
                    return false;
                break;

            case VenatorAbility.HexLinedSnapTrap:
                var extraTrapCapacity = venator.UnlockedUpgrades.Contains(VenatorUpgrade.SnapTrapCapacity) ? 1 : 0;
                if (!TryConsumeCharge(ability, venator.UpgradeLevel, now,
                        ref venator.SnapTrapCharges, ref venator.SnapTrapReadyAt, extraTrapCapacity))
                    return false;
                break;

            case VenatorAbility.IraDomini:
                if (!TryConsumeCharge(ability, venator.UpgradeLevel, now,
                        ref venator.IraDominiCharges, ref venator.IraDominiReadyAt))
                    return false;
                break;

            default:
                return false;
        }

        Dirty(uid, venator);
        return true;
    }

    /// <summary>Restores a bounded number of charges after reload/refill logic runs.</summary>
    public void RestoreCharge(EntityUid uid, VenatorAbility ability, int amount = 1)
    {
        if (amount <= 0 || !TryComp<VenatorComponent>(uid, out var venator))
            return;

        switch (ability)
        {
            case VenatorAbility.ConsecratingGrenade:
                venator.ConsecratingGrenadeCharges = Math.Min(venator.ConsecratingGrenadeCharges + amount, GetMaxCharges(ability, venator.UpgradeLevel));
                break;
            case VenatorAbility.Gutshot:
                venator.GutshotCharges = Math.Min(venator.GutshotCharges + amount, GetMaxCharges(ability, venator.UpgradeLevel));
                break;
            case VenatorAbility.HexLinedSnapTrap:
                var trapMaximum = GetMaxCharges(ability, venator.UpgradeLevel) + (venator.UnlockedUpgrades.Contains(VenatorUpgrade.SnapTrapCapacity) ? 1 : 0);
                venator.SnapTrapCharges = Math.Min(venator.SnapTrapCharges + amount, trapMaximum);
                break;
            case VenatorAbility.IraDomini:
                venator.IraDominiCharges = Math.Min(venator.IraDominiCharges + amount, GetMaxCharges(ability, venator.UpgradeLevel));
                break;
        }

        Dirty(uid, venator);
    }

    /// <summary>Advances the weapon's upgrade rank. Ranks are clamped to 0..3.</summary>
    public bool SetUpgradeLevel(EntityUid uid, int level)
    {
        if (!TryComp<VenatorComponent>(uid, out var venator))
            return false;

        var next = Math.Clamp(level, 0, 3);
        if (next == venator.UpgradeLevel)
            return false;

        var oldGrenadeMax = GetMaxCharges(VenatorAbility.ConsecratingGrenade, venator.UpgradeLevel);
        var extraTrapCapacity = venator.UnlockedUpgrades.Contains(VenatorUpgrade.SnapTrapCapacity) ? 1 : 0;
        var oldTrapMax = GetMaxCharges(VenatorAbility.HexLinedSnapTrap, venator.UpgradeLevel) + extraTrapCapacity;
        venator.UpgradeLevel = next;

        var newGrenadeMax = GetMaxCharges(VenatorAbility.ConsecratingGrenade, next);
        var newTrapMax = GetMaxCharges(VenatorAbility.HexLinedSnapTrap, next) + extraTrapCapacity;
        venator.ConsecratingGrenadeCharges = Math.Min(newGrenadeMax, venator.ConsecratingGrenadeCharges + Math.Max(0, newGrenadeMax - oldGrenadeMax));
        venator.SnapTrapCharges = Math.Min(newTrapMax, venator.SnapTrapCharges + Math.Max(0, newTrapMax - oldTrapMax));
        Dirty(uid, venator);
        return true;
    }


    /// <summary>Adds one progression point to the weapon.</summary>
    public bool GrantUpgradePoint(EntityUid uid, int amount = 1)
    {
        if (amount <= 0 || !TryComp<VenatorComponent>(uid, out var venator))
            return false;

        venator.UpgradePoints = Math.Min(venator.UpgradePoints + amount, 9);
        Dirty(uid, venator);
        return true;
    }

    /// <summary>
    /// Purchases an upgrade node if its rank requirement is met and a point is available.
    /// Rank 1/2/3 are the three upgrade tiers; each node can only be purchased once.
    /// </summary>
    public bool TryPurchaseUpgrade(EntityUid uid, VenatorUpgrade upgrade)
    {
        if (!TryComp<VenatorComponent>(uid, out var venator) ||
            venator.UpgradePoints <= 0 ||
            venator.UnlockedUpgrades.Contains(upgrade))
            return false;

        var requiredRank = upgrade switch
        {
            VenatorUpgrade.ConsecratingBlast or VenatorUpgrade.GutshotImpact => 1,
            VenatorUpgrade.LingeringConsecration or VenatorUpgrade.WallPin or
                VenatorUpgrade.SnapTrapReveal or VenatorUpgrade.IraDominiPiercing or VenatorUpgrade.BlessedReload => 2,
            VenatorUpgrade.SnapTrapCapacity or VenatorUpgrade.IraDominiExecution => 3,
            _ => int.MaxValue,
        };

        if (venator.UpgradeLevel < requiredRank)
            return false;

        venator.UpgradePoints--;
        venator.UnlockedUpgrades.Add(upgrade);
        if (upgrade == VenatorUpgrade.SnapTrapCapacity)
            venator.SnapTrapCharges = Math.Min(venator.SnapTrapCharges + 1, GetMaxCharges(VenatorAbility.HexLinedSnapTrap, venator.UpgradeLevel) + 1);
        Dirty(uid, venator);
        return true;
    }

    private static bool TryConsumeCharge(
        VenatorAbility ability,
        int upgradeLevel,
        TimeSpan now,
        ref int charges,
        ref TimeSpan readyAt,
        int extraMaximum = 0)
    {
        // A stored charge can always be spent. The cooldown gates regeneration,
        // not activation; otherwise additional charges from rank upgrades are unusable.
        var maximum = GetMaxCharges(ability, upgradeLevel) + extraMaximum;
        if (charges < maximum && now >= readyAt)
        {
            charges++;
            readyAt = now + GetCooldown(ability, upgradeLevel);
        }

        if (charges <= 0)
            return false;

        charges--;

        // Spending the last full charge starts its regeneration timer.
        if (charges < maximum && readyAt <= now)
            readyAt = now + GetCooldown(ability, upgradeLevel);

        return true;
    }

    public static TimeSpan GetCooldown(VenatorAbility ability, int upgradeLevel)
    {
        var seconds = ability switch
        {
            VenatorAbility.ConsecratingGrenade => 25d,
            VenatorAbility.Gutshot => 20d,
            VenatorAbility.HexLinedSnapTrap => 8d,
            VenatorAbility.IraDomini => 160d,
            _ => 0d,
        };

        return TimeSpan.FromSeconds(seconds);
    }

    public static int GetMaxCharges(VenatorAbility ability, int upgradeLevel)
    {
        return ability switch
        {
            VenatorAbility.ConsecratingGrenade => 1,
            VenatorAbility.Gutshot => 1,
            VenatorAbility.HexLinedSnapTrap => 2,
            VenatorAbility.IraDomini => 1,
            _ => 0,
        };
    }
}
