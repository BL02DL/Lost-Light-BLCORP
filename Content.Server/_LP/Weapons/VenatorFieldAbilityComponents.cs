namespace Content.Server._LP.Weapons;

/// <summary>Fuse and explosion tuning for a thrown Consecrating Grenade.</summary>
[RegisterComponent]
public sealed partial class VenatorGrenadeComponent : Component
{
    [DataField]
    public TimeSpan Fuse = TimeSpan.FromSeconds(1.25);

    [DataField]
    public float Intensity = 35f;

    [DataField]
    public float BurnRadius = 4.5f;

    [DataField]
    public TimeSpan BurnDuration = TimeSpan.FromSeconds(3.5);

    [DataField]
    public float BurnDamagePerSecond = 10f;

    [DataField]
    public float Slope = 2f;

    [DataField]
    public float MaxTileIntensity = 3f;

    [DataField]
    public string ExplosionType = "Default";

    /// <summary>Entity that launched the grenade.</summary>
    [DataField]
    public EntityUid? Thrower;

    [DataField]
    public EntityUid? Weapon;

    public bool RewardGranted;

    public TimeSpan DetonateAt;
}

/// <summary>
/// A single-use hex-lined snare. Its prototype must provide a collidable fixture.
/// </summary>
[RegisterComponent]
public sealed partial class VenatorSnapTrapComponent : Component
{
    [DataField]
    public TimeSpan ArmDelay = TimeSpan.FromSeconds(0.5);

    [DataField]
    public TimeSpan RootDuration = TimeSpan.FromSeconds(1.25);

    [DataField]
    public TimeSpan RevealDuration = TimeSpan.FromSeconds(6);

    [DataField]
    public float Damage = 80f;

    public TimeSpan ArmedAt;

    /// <summary>Placement time, used to remove the oldest trap when capacity is exceeded.</summary>
    public TimeSpan PlacedAt;

    [DataField]
    public TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    [DataField]
    public bool Consumed;

    [DataField]
    public EntityUid? Placer;

    [DataField]
    public EntityUid? Weapon;

    public TimeSpan ExpiresAt;
}


/// <summary>Marks a target revealed by a Venator snap trap until the expiry time.</summary>
[RegisterComponent]
public sealed partial class VenatorRevealedComponent : Component
{
    public TimeSpan ExpiresAt;
    public bool WasStealthed;
}


/// <summary>Temporary burning state applied by Consecrating Grenade.</summary>
[RegisterComponent]
public sealed partial class VenatorBurningComponent : Component
{
    public TimeSpan ExpiresAt;
    public TimeSpan NextDamageAt;

    [DataField]
    public float DamagePerTick = 10f;
}


/// <summary>Prevents one buckshot shell from stacking stagger and knockback six times.</summary>
[RegisterComponent]
public sealed partial class VenatorGutshotHitCooldownComponent : Component
{
    public TimeSpan KnockbackReadyAt;
    public TimeSpan StunReadyAt;
    public TimeSpan WallPinExpiresAt;
}
