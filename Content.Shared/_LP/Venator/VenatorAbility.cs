namespace Content.Shared._LP.Venator;

/// <summary>Stable ability identifiers used by Venator input, UI and server systems.</summary>
public enum VenatorAbility : byte
{
    ConsecratingGrenade,
    Gutshot,
    HexLinedSnapTrap,
    IraDomini,
}

/// <summary>Upgrade nodes available to the Venator's three-rank progression.</summary>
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
