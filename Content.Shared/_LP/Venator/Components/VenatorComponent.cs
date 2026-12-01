using Content.Shared._LP.Venator;
using Robust.Shared.GameStates;

namespace Content.Shared._LP.Venator.Components;

/// <summary>
/// Runtime state for the Venator weapon. Ability effects are resolved server-side;
/// this component only stores authoritative charges, cooldowns and upgrade rank.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VenatorComponent : Component
{
    [DataField, AutoNetworkedField]
    public int UpgradeLevel;

    [DataField, AutoNetworkedField]
    public int UpgradePoints;

    [DataField, AutoNetworkedField]
    public int ProgressionGoodDeeds;

    [DataField, AutoNetworkedField]
    public HashSet<VenatorUpgrade> UnlockedUpgrades = new();

    [DataField, AutoNetworkedField]
    public int ConsecratingGrenadeCharges = 1;

    [DataField, AutoNetworkedField]
    public int GutshotCharges = 1;

    [DataField, AutoNetworkedField]
    public int SnapTrapCharges = 2;

    [DataField, AutoNetworkedField]
    public int IraDominiCharges = 1;

    [DataField, AutoNetworkedField]
    public int IraDominiStakesRemaining;

    [DataField, AutoNetworkedField]
    public bool IraDominiLoaded;

    [DataField, AutoNetworkedField]
    public bool IraDominiBlessed;

    [DataField, AutoNetworkedField]
    public TimeSpan IraDominiExpiresAt;

    [DataField, AutoNetworkedField]
    public int IraDominiStakeIndex;

    [DataField, AutoNetworkedField]
    public TimeSpan ConsecratingGrenadeReadyAt;

    [DataField, AutoNetworkedField]
    public TimeSpan GutshotReadyAt;

    [DataField, AutoNetworkedField]
    public TimeSpan SnapTrapReadyAt;

    [DataField, AutoNetworkedField]
    public TimeSpan IraDominiReadyAt;
}
