using Robust.Shared.GameObjects;

namespace Content.Shared._LP.Venator.Events;

/// <summary>Raised after a Bible successfully heals a living target.</summary>
public sealed class VenatorBibleHealingEvent : EntityEventArgs
{
    public EntityUid Performer { get; }
    public EntityUid Target { get; }

    public VenatorBibleHealingEvent(EntityUid performer, EntityUid target)
    {
        Performer = performer;
        Target = target;
    }
}
