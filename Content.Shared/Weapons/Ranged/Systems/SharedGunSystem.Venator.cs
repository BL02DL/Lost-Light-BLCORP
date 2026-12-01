using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    /// <summary>
    /// Refills a ballistic provider to its configured capacity and refreshes its visuals and ammo counter.
    /// Intended for server-side weapon systems with a timed reload.
    /// </summary>
    public void RefillBallisticAmmo(Entity<BallisticAmmoProviderComponent> ent)
    {
        ent.Comp.UnspawnedCount = Math.Max(0, ent.Comp.Capacity - ent.Comp.Container.ContainedEntities.Count);
        DirtyField(ent.AsNullable(), nameof(BallisticAmmoProviderComponent.UnspawnedCount));
        UpdateBallisticAppearance(ent);
        UpdateAmmoCount(ent.Owner);
    }
}
