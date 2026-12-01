using System.Numerics;
using Content.Shared._LP.Venator;
using Content.Shared._LP.Venator.Systems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._LP.Weapons;

public sealed class VenatorUpgradeBoundUserInterface : BoundUserInterface
{
    private VenatorUpgradeWindow? _window;
    private VenatorUpgradeMenuState? _lastState;
    public VenatorUpgradeBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) { }
    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VenatorUpgradeWindow>();
        if (_lastState is { } state)
            ApplyState(state);
    }
    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VenatorUpgradeMenuState menuState)
        {
            _lastState = menuState;
            ApplyState(menuState);
        }
    }
    private void ApplyState(VenatorUpgradeMenuState state)
    {
        _window?.UpdateState(state, upgrade => SendMessage(new VenatorUpgradePurchaseMessage(upgrade)));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { _window?.Close(); _window = null; }
    }
}

public sealed class VenatorUpgradeWindow : DefaultWindow
{
    private readonly Label _summary;
    private readonly BoxContainer _entries;
    private static readonly VenatorUpgrade[] Upgrades =
    [
        VenatorUpgrade.ConsecratingBlast, VenatorUpgrade.GutshotImpact,
        VenatorUpgrade.LingeringConsecration, VenatorUpgrade.WallPin,
        VenatorUpgrade.SnapTrapReveal, VenatorUpgrade.IraDominiPiercing,
        VenatorUpgrade.BlessedReload, VenatorUpgrade.SnapTrapCapacity,
        VenatorUpgrade.IraDominiExecution,
    ];
    public VenatorUpgradeWindow()
    {
        Title = Loc.GetString("venator-upgrade-menu");
        MinSize = SetSize = new Vector2(460, 420);
        _summary = new Label();
        _entries = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8, HorizontalExpand = true };
        var scroll = new ScrollContainer { VerticalExpand = true, HorizontalExpand = true };
        scroll.AddChild(_entries);
        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 10, Margin = new Thickness(10), VerticalExpand = true, HorizontalExpand = true };
        root.AddChild(_summary);
        root.AddChild(scroll);
        ContentsContainer.AddChild(root);
    }
    public void UpdateState(VenatorUpgradeMenuState state, Action<VenatorUpgrade> purchase)
    {
        _summary.Text = Loc.GetString("venator-upgrade-menu-status", ("rank", state.Rank), ("deeds", state.GoodDeeds), ("points", state.Points), ("traps", state.TrapCount), ("trapLimit", state.TrapLimit));
        _entries.Children.Clear();

        for (var tier = 1; tier <= 3; tier++)
        {
            _entries.AddChild(new Label { Text = Loc.GetString($"venator-upgrade-rank-{tier}") });

            foreach (var upgrade in Upgrades)
            {
                var rank = GetRequiredRank(upgrade);
                if (rank != tier)
                    continue;

                var name = Loc.GetString($"venator-upgrade-{upgrade.ToString().ToLowerInvariant()}");
                var owned = state.Unlocked.Contains(upgrade);
                var button = new Button
                {
                    Text = owned ? Loc.GetString("venator-upgrade-owned", ("upgrade", name)) : Loc.GetString("venator-upgrade-entry", ("upgrade", name), ("rank", rank)),
                    ToolTip = Loc.GetString($"venator-upgrade-{upgrade.ToString().ToLowerInvariant()}-desc"),
                    Disabled = owned || state.Points <= 0 || state.Rank < rank,
                    HorizontalExpand = true,
                };
                button.OnPressed += _ => purchase(upgrade);
                _entries.AddChild(button);
            }
        }
    }

    private static int GetRequiredRank(VenatorUpgrade upgrade) => upgrade switch
    {
        VenatorUpgrade.ConsecratingBlast or VenatorUpgrade.GutshotImpact => 1,
        VenatorUpgrade.LingeringConsecration or VenatorUpgrade.WallPin or
            VenatorUpgrade.SnapTrapReveal or VenatorUpgrade.IraDominiPiercing or VenatorUpgrade.BlessedReload => 2,
        _ => 3,
    };
}
