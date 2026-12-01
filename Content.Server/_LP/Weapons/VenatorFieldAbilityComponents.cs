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

    public TimeSpan DetonateAt;
}

/// <summary>
/// A single-use hex-lined snare. Its prototype must provide a collidable fixture.
/// </summary>
[RegisterComponent]
public sealed partial class VenatorSnapTrapComponent : Component
{
    [DataField]
    public TimeSpan RootDuration = TimeSpan.FromSeconds(2.5);

    [DataField]
    public TimeSpan Lifetime = TimeSpan.FromSeconds(35);

    [DataField]
    public bool Consumed;

    [DataField]
    public EntityUid? Placer;
    
    public TimeSpan ExpiresAt;
}
