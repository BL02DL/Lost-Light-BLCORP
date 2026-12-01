using Robust.Shared.GameStates;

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
    public float ReloadCooldown = 160f;

    public int ShotsFired;

    public TimeSpan? ReloadAt;
}

/// <summary>
/// Marks the final blessed stake. The hit system adds the low-health finisher.
/// </summary>
[RegisterComponent]
public sealed partial class VenatorBlessedStakeComponent : Component
{
    [DataField]
    public float ExecuteThreshold = 0.08f;

    [DataField]
    public float ExecuteBonusFraction = 0.08f;
}
