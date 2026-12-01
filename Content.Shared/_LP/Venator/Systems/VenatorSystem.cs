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
                if (now < venator.ConsecratingGrenadeReadyAt || venator.ConsecratingGrenadeCharges <= 0)
                    return false;
                venator.ConsecratingGrenadeCharges--;
                venator.ConsecratingGrenadeReadyAt = now + GetCooldown(ability, venator.UpgradeLevel);
                break;

            case VenatorAbility.Gutshot:
                if (now < venator.GutshotReadyAt || venator.GutshotCharges <= 0)
                    return false;
                venator.GutshotCharges--;
                venator.GutshotReadyAt = now + GetCooldown(ability, venator.UpgradeLevel);
                break;

            case VenatorAbility.HexLinedSnapTrap:
                if (now < venator.SnapTrapReadyAt || venator.SnapTrapCharges <= 0)
                    return false;
                venator.SnapTrapCharges--;
                venator.SnapTrapReadyAt = now + GetCooldown(ability, venator.UpgradeLevel);
                break;

            case VenatorAbility.IraDomini:
                if (now < venator.IraDominiReadyAt || venator.IraDominiCharges <= 0)
                    return false;
                venator.IraDominiCharges--;
                venator.IraDominiReadyAt = now + GetCooldown(ability, venator.UpgradeLevel);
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
                venator.SnapTrapCharges = Math.Min(venator.SnapTrapCharges + amount, GetMaxCharges(ability, venator.UpgradeLevel));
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

        venator.UpgradeLevel = next;
        venator.ConsecratingGrenadeCharges = Math.Min(venator.ConsecratingGrenadeCharges, GetMaxCharges(VenatorAbility.ConsecratingGrenade, next));
        venator.SnapTrapCharges = Math.Min(venator.SnapTrapCharges, GetMaxCharges(VenatorAbility.HexLinedSnapTrap, next));
        Dirty(uid, venator);
        return true;
    }

    public static TimeSpan GetCooldown(VenatorAbility ability, int upgradeLevel)
    {
        var reduction = Math.Clamp(upgradeLevel, 0, 3) * 0.05;
        var seconds = ability switch
        {
            VenatorAbility.ConsecratingGrenade => 18d,
            VenatorAbility.Gutshot => 10d,
            VenatorAbility.HexLinedSnapTrap => 22d,
            VenatorAbility.IraDomini => 30d,
            _ => 0d,
        };

        return TimeSpan.FromSeconds(seconds * (1d - reduction));
    }

    public static int GetMaxCharges(VenatorAbility ability, int upgradeLevel)
    {
        var rank = Math.Clamp(upgradeLevel, 0, 3);
        return ability switch
        {
            VenatorAbility.ConsecratingGrenade => 1 + (rank >= 2 ? 1 : 0),
            VenatorAbility.Gutshot => 1,
            VenatorAbility.HexLinedSnapTrap => 1 + (rank >= 1 ? 1 : 0),
            VenatorAbility.IraDomini => 1,
            _ => 0,
        };
    }
}
