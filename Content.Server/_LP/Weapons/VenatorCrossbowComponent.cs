
namespace Content.Server._LP.Weapons;

/// <summary>
/// Tracks the three-stake magazine and the long reload cycle of Ira Domini.
/// </summary>
[RegisterComponent]
public sealed partial class VenatorCrossbowComponent : Component
{
    [DataField]
    public int ShotsPerLoad = 3;

    [DataField]
    public float ReloadCooldown = 0.8f;

    public EntityUid? LastShooter;
    public TimeSpan LastShotAt;

    public int ShotsFired;

    public TimeSpan? ReloadAt;
}

/// <summary>
/// Marks the final Ira Domini projectile so its hit handler can apply the finisher.
/// </summary>
[RegisterComponent]
public sealed partial class VenatorBlessedStakeComponent : Component
{
}

/// <summary>Tracks the source Venator so a confirmed stake kill advances its progression.</summary>
[RegisterComponent]
public sealed partial class VenatorStakeComponent : Component
{
    public EntityUid Weapon;
    public bool KillAwarded;
}

/// <summary>Links a spawned Gutshot sawed-off to the Venator that produced it.</summary>
[RegisterComponent]
public sealed partial class VenatorGutshotShotgunComponent : Component
{
    public EntityUid Weapon;
}

/// <summary>Links a fired Gutshot pellet to the Venator upgrades that empowered it.</summary>
[RegisterComponent]
public sealed partial class VenatorGutshotPelletComponent : Component
{
    public EntityUid Weapon;
    public EntityUid? Shooter;
}
