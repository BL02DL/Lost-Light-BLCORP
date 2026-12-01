using Content.Shared.Actions;

namespace Content.Shared._LP.Venator.Events;

/// <summary>Throws a Consecrating Grenade to the selected map coordinates.</summary>
public sealed partial class VenatorGrenadeActionEvent : WorldTargetActionEvent { }

/// <summary>Places a Hex-Lined Snap Trap at the selected map coordinates.</summary>
public sealed partial class VenatorSnapTrapActionEvent : WorldTargetActionEvent { }

/// <summary>Creates the Venator's one-shot sawed-off Gutshot shotgun.</summary>
public sealed partial class VenatorGutshotActionEvent : InstantActionEvent { }

/// <summary>Empowers the next three stakes with Ira Domini.</summary>
public sealed partial class VenatorIraDominiActionEvent : InstantActionEvent { }

/// <summary>Opens the dedicated Venator upgrade interface.</summary>
public sealed partial class VenatorUpgradeMenuActionEvent : InstantActionEvent { }
