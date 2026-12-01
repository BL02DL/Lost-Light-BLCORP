using Robust.Shared.Serialization;

namespace Content.Shared._LP.Venator;

/// <summary>Bound user-interface identifiers for the Venator weapon.</summary>
[Serializable, NetSerializable]
public enum VenatorUiKey : byte
{
    Key,
}

/// <summary>Stable ability identifiers used by Venator input, UI and server systems.</summary>
[Serializable, NetSerializable]
public enum VenatorAbility : byte
{
    ConsecratingGrenade,
    Gutshot,
    HexLinedSnapTrap,
    IraDomini,
}

/// <summary>Upgrade nodes available to the Venator's three-rank progression.</summary>
[Serializable, NetSerializable]
public enum VenatorUpgrade : byte
{
    ConsecratingBlast,
    LingeringConsecration,
    GutshotImpact,
    WallPin,
    SnapTrapCapacity,
    SnapTrapReveal,
    IraDominiPiercing,
    IraDominiExecution,
    BlessedReload,
}
