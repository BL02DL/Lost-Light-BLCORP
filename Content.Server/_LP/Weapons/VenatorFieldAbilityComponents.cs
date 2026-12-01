namespace Content.Server._LP.Weapons;

/// <summary>Fuse and explosion tuning for a thrown Consecrating Grenade.</summary>
[RegisterComponent]
public sealed partial class VenatorGrenadeComponent : Component
{
    [DataField]
    public TimeSpan Fuse = TimeSpan.FromSeconds(1.25);

    [DataField]
    public float Intensity = 18f;

    [DataField]
    public float Slope = 2f;

    [DataField]
    public float MaxTileIntensity = 3f;

    [DataField]
    public string ExplosionType = "Default";

    /// <summary>Whether the Lingering Consecration upgrade grants a delayed second blast.</summary>
    [DataField]
    public bool Lingering;

    /// <summary>True after the initial blast has been queued.</summary>
    public bool Detonated;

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

    [DataField]
    public TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    [DataField]
    public bool Consumed;

    [DataField]
    public EntityUid? Placer;

    public TimeSpan ExpiresAt;
}


/// <summary>Marks a target revealed by a Venator snap trap until the expiry time.</summary>
[RegisterComponent]
public sealed partial class VenatorRevealedComponent : Component
{
    public TimeSpan ExpiresAt;
}
