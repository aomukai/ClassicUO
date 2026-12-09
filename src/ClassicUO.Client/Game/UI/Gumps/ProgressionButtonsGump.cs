// SPDX-License-Identifier: BSD-2-Clause
using System;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps;

internal sealed class ProgressionButtonsGump : Gump
{
    private readonly Label _heading;
    private readonly PointButton _stats, _talents;
    private int _lastStats, _lastTalents;
    private uint _lastNotice;
    public ProgressionButtonsGump(World world) : base(world, 0, 0)
    {
        X = 8;
        Y = 70;
        CanMove = CanCloseWithRightClick = false;
        Add(new AlphaBlendControl(0.85f) { Width = 252, Height = 68, AcceptMouseInput = false });
        Add(_heading = new Label("Points available", true, 0x35) { X = 8, Y = 4, AcceptMouseInput = false });
        Add(_stats = new PointButton(8, "Spend attribute points", () => GameActions.OpenStatusBar(world)));
        Add(_talents = new PointButton(130, "Spend talent points", () => GameActions.Say("[Class")));
    }
    public override void Update()
    {
        bool ready = ClassCombatClient.Enabled && ClassStatsClient.Ready && World.InGame;
        int stats = ready ? ClassStatsClient.Get(StatField.Points) : 0;
        int talents = ready ? ClassStatsClient.Get(StatField.TalentPoints) : 0;
        bool leveled = ready && ClassStatsClient.LevelUpUntil != 0
            && unchecked((int)(ClassStatsClient.LevelUpUntil - Time.Ticks)) > 0;
        IsVisible = ready && (stats > 0 || talents > 0 || leveled);
        _heading.Text = leveled ? $"LEVEL {ClassStatsClient.Get(StatField.Level)}!" : "Points available";
        _stats.SetPoints("Stats", stats);
        _talents.SetPoints("Talents", talents);
        if (IsVisible && (stats > _lastStats || talents > _lastTalents || ClassStatsClient.LevelUpUntil != _lastNotice))
        {
            BringOnTop();
        }
        _lastStats = stats;
        _lastTalents = talents;
        _lastNotice = ClassStatsClient.LevelUpUntil;
        base.Update();
    }
    private sealed class PointButton : Control
    {
        private readonly Label _caption;
        private readonly Action _click;
        public PointButton(int x, string tooltip, Action click)
        {
            X = x;
            Y = 30;
            Width = 114;
            Height = 30;
            WantUpdateSize = false;
            AcceptMouseInput = true;
            _click = click;
            Add(new Line(0, 0, Width, Height, 0xFF494337) { AcceptMouseInput = false });
            Add(_caption = new Label("", true, 0x35) { X = 7, Y = 6, AcceptMouseInput = false });
            SetTooltip(tooltip);
        }
        public void SetPoints(string label, int points)
        {
            IsVisible = points > 0;
            _caption.Text = $"{label} +{points}";
        }
        protected override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            if (button == MouseButtonType.Left && MouseIsOver)
            {
                _click();
                Mouse.CancelDoubleClick = true;
            }
            base.OnMouseUp(x, y, button);
        }
    }
}
