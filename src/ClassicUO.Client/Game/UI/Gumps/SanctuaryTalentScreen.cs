// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Linq;
using System.Text.Json;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.IO;
using ClassicUO.Network;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps;

internal sealed class SanctuaryTalentScreen : Control
{
    private const int MinimumWidth = 612;
    private const int MinimumHeight = 440;
    private const int MaximumWidth = 960;
    private const int MaximumHeight = 544;
    private const int DetailLeft = 439;
    private const int DetailTop = 100;
    private const ushort TextHue = 0x0481;
    private const ushort GoldHue = 0x0035;
    private const uint Brass = 0xFF345681;
    private static readonly int[] Tiers = [1, 6, 12, 18, 24, 30];

    private readonly Gump _gump;
    private readonly TalentMenuData _data;
    private readonly int[] _draft;
    private readonly TalentTile[] _tiles;
    private readonly Label _points;
    private readonly Label _message;
    private readonly SanctuarySheetButton _apply;
    private readonly SanctuarySheetButton _reset;
    private readonly Label _detailTitle;
    private readonly ScrollArea _detailScroll;
    private readonly Label _description;
    private readonly ComparisonRows _metrics;
    private readonly Label _requirements;
    private readonly Label _milestones;
    private readonly Label _synergies;
    private int _pending;
    private int _selected = -1;
    private uint _requestAt;
    private uint _request;
    private static uint _nextSequence;

    internal static bool TryAttach(Gump gump, string[] lines)
    {
        if (gump.ServerSerial != ClassGumpProtocol.Talents || lines is not { Length: > 0 }
            || !lines[^1].StartsWith(ClassGumpProtocol.MenuPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        TalentMenuData data;
        try
        {
            data = JsonSerializer.Deserialize(lines[^1][ClassGumpProtocol.MenuPrefix.Length..], TalentMenuJsonContext.Default.TalentMenuData);
        }
        catch (JsonException)
        {
            return false;
        }

        if (data?.Trees is not { Length: 3 } || data.Skills?.Length != data.Trees.Length * ClassGumpProtocol.SkillsPerTree
            || data.MaxRank is < 1 or > 20
            || data.Skills.Any(s => s?.Prerequisites == null || !Tiers.Contains(s.Level)
                || s.Prerequisites.Any(i => i < 0 || i >= data.Skills.Length)
                || s.Dependencies?.Any(i => i < 0 || i >= data.Skills.Length) == true))
        {
            return false;
        }

        var viewport = Client.Game.ClientBounds;
        gump.WantUpdateSize = false;
        gump.Width = Math.Clamp(viewport.Width - 20, MinimumWidth, MaximumWidth);
        gump.Height = Math.Clamp(viewport.Height - 24, MinimumHeight, MaximumHeight);
        gump.X = Math.Clamp(gump.X, 0, Math.Max(0, viewport.Width - gump.Width));
        gump.Y = Math.Clamp(gump.Y, 0, Math.Max(0, viewport.Height - gump.Height));
        gump.Add(new SanctuaryTalentScreen(gump, data));
        return true;
    }

    private SanctuaryTalentScreen(Gump gump, TalentMenuData data)
    {
        _gump = gump;
        _data = data;
        _draft = new int[data.Skills.Length];
        _tiles = new TalentTile[data.Skills.Length];
        Width = gump.Width;
        Height = gump.Height;
        CanMove = true;
        WantUpdateSize = false;

        Add(new SanctuaryBackdrop("character-frame", Width, Height, headerHeight: 62));
        Caption(26, 11, $"{data.Title}  ·  Level {data.Level}", font: 0);
        Caption(26, 38, data.Level == 99 ? $"{data.Experience:N0} XP" : $"{data.Experience:N0} / {data.NextLevel:N0} XP");
        _points = Caption(330, 37, "", GoldHue);
        Add(new SanctuarySheetButton(Width - 84, 22, 58, "Close", () => Reply(0)));

        const int gridLeft = 27, treeWidth = 132, firstRow = 106;
        int footer = Height - 67;
        int rowHeight = (footer - firstRow - 3) / Tiers.Length;
        for (var tier = 0; tier < Tiers.Length; tier++)
        {
            Caption(12, firstRow + 12 + tier * rowHeight, Tiers[tier].ToString(), GoldHue);
            if (tier > 0)
                Rule(gridLeft, firstRow - 1 + tier * rowHeight, treeWidth * 3, 1, 0xFF253049);
        }

        for (var tree = 0; tree < data.Trees.Length; tree++)
        {
            int left = gridLeft + tree * treeWidth;
            Add(new Label(data.Trees[tree], true, GoldHue, maxwidth: treeWidth - 6, font: 1,
                align: Assets.TEXT_ALIGN_TYPE.TS_CENTER) { X = left + 3, Y = 66 });
            if (tree > 0)
                Rule(left, 63, 1, footer - 66, Brass);
            for (var tier = 0; tier < Tiers.Length; tier++)
            {
                var nodes = Enumerable.Range(tree * ClassGumpProtocol.SkillsPerTree, ClassGumpProtocol.SkillsPerTree)
                    .Where(i => data.Skills[i].Level == Tiers[tier]).ToArray();
                int pitch = nodes.Length > 2 ? 44 : 51;
                for (var column = 0; column < nodes.Length; column++)
                {
                    int index = nodes[column];
                    int x = left + (treeWidth - ((nodes.Length - 1) * pitch + 44)) / 2 + column * pitch;
                    var tile = Add(new TalentTile(x, firstRow + tier * rowHeight, data.Skills[index], TileTooltip(data.Skills[index]),
                        direction => Change(index, direction)));
                    tile.MouseEnter += (_, _) => Select(index);
                    _tiles[index] = tile;
                }
            }
        }

        Rule(424, 63, 1, footer - 66, Brass);
        int panelWidth = Width - DetailLeft - 22;
        int detailWidth = panelWidth - 18;
        _detailTitle = Add(new Label("", true, GoldHue, maxwidth: detailWidth, font: 0) { X = DetailLeft, Y = 66 });
        _detailScroll = Add(new ScrollArea(DetailLeft, DetailTop, panelWidth, footer - DetailTop - 8, normalScrollbar: true)
            { CanMove = false });
        _description = DetailLabel(detailWidth);
        _milestones = DetailLabel(detailWidth, GoldHue);
        _requirements = DetailLabel(detailWidth);
        _synergies = DetailLabel(detailWidth);
        _metrics = _detailScroll.Add(new ComparisonRows(detailWidth));

        Rule(21, footer, Width - 43, 1, Brass);
        _message = Caption(26, footer + 5, "");
        Add(new SanctuarySheetButton(26, footer + 31, 100, "Mouse Skills", () => Reply(ClassGumpProtocol.MouseSkills)));
        Add(new SanctuarySheetButton(134, footer + 31, 64, "Pets", () => Reply(ClassGumpProtocol.Pets)));
        _reset = Add(new SanctuarySheetButton(Width - 189, footer + 31, 69, "Reset", Reset));
        _apply = Add(new SanctuarySheetButton(Width - 112, footer + 31, 86, "Apply", Apply, primary: true));
        _selected = 0;
        Refresh();
    }

    private Label DetailLabel(int width, ushort hue = TextHue) =>
        _detailScroll.Add(new Label("", true, hue, maxwidth: width, font: 1));

    private Label Caption(int x, int y, string text, ushort hue = TextHue, byte font = 1) =>
        Add(new Label(text, true, hue, font: font) { X = x, Y = y, AcceptMouseInput = false });

    private void Rule(int x, int y, int width, int height, uint color) =>
        Add(new Line(x, y, width, height, color) { AcceptMouseInput = false });

    private int Rank(int index) => _data.Skills[index].Learned + _draft[index];

    private string Requirement(int index)
    {
        var skill = _data.Skills[index];
        int rank = Rank(index);
        if (rank >= _data.MaxRank)
            return "Maximum rank reached.";
        if (_data.Level < skill.Level + rank)
            return $"Requires character level {skill.Level + rank}.";
        foreach (int prerequisite in skill.Prerequisites)
        {
            if (Rank(prerequisite) == 0)
                return $"Requires {_data.Skills[prerequisite].Name}.";
        }
        return _pending < _data.Points ? null : "No unspent points.";
    }

    private void Select(int index)
    {
        if (_selected == index)
            return;

        _selected = index;
        RefreshDetails();
    }

    private void RefreshDetails()
    {
        if (_selected < 0)
            return;

        var skill = _data.Skills[_selected];
        _detailTitle.Text = skill.Name;
        _description.Text = skill.Description;
        _milestones.Text = skill.Mechanics;
        _requirements.Text = Dependencies(skill);
        _synergies.Text = Synergies(skill);
        _detailScroll.Y = Math.Max(DetailTop, _detailTitle.Y + _detailTitle.Height + 6);
        _detailScroll.Height = Height - 75 - _detailScroll.Y;
        _detailScroll.ScrollToStart();
        _request = 0;
        _requestAt = Time.Ticks + 125;
        ShowDetails("");
    }

    private void ShowDetails(string stats)
    {
        bool compare = Rank(_selected) < _data.MaxRank;
        _metrics.Show(stats, Rank(_selected), compare, _pending > 0);

        int y = 0;
        Place(_description, _description.Text);
        Place(_metrics, "Hard points");
        Place(_requirements, _requirements.Text);
        Place(_synergies, _synergies.Text);
        Place(_milestones, _milestones.Text);

        void Place(Control control, string text)
        {
            control.IsVisible = !string.IsNullOrWhiteSpace(text);
            if (!control.IsVisible)
                return;
            control.Y = y;
            y += control.Height + 8;
        }
    }

    private string Dependencies(TalentMenuSkill skill)
    {
        var required = skill.Dependencies ?? skill.Prerequisites;
        return $"Requires character level {skill.Level}" + (required.Length == 0 ? "" : "\n"
            + string.Join(", ", required.Select(index => _data.Skills[index].Name)));
    }

    private static string Synergies(TalentMenuSkill skill)
    {
        string receives = skill.Synergies is { Length: > 0 } bonuses ? $"Synergies\n{string.Join('\n', bonuses)}" : "";
        string improves = skill.Improves is { Length: > 0 } affected ? $"Improves\n{string.Join('\n', affected)}" : "";
        return receives.Length == 0 ? improves : improves.Length == 0 ? receives : receives + "\n\n" + improves;
    }

    private string TileTooltip(TalentMenuSkill skill) => $"{skill.Name}\n{Dependencies(skill)}";

    public override void Update()
    {
        base.Update();
        if (_selected < 0 || _request != 0 || unchecked((int)(Time.Ticks - _requestAt)) < 0)
            return;

        _request = ++_nextSequence;
        var writer = new StackDataWriter(ClassGumpProtocol.PreviewRequestLength);
        writer.WriteUInt8(0xBF);
        writer.WriteUInt16BE(ClassGumpProtocol.PreviewRequestLength);
        writer.WriteUInt16BE(ClassGumpProtocol.PreviewSubCommand);
        writer.WriteUInt8(ClassGumpProtocol.PreviewVersion);
        writer.WriteUInt32BE(_request);
        writer.WriteUInt8((byte)_selected);
        foreach (int points in _draft)
            writer.WriteUInt8((byte)('A' + points));
        NetClient.Socket.Send(writer.BufferWritten);
        writer.Dispose();
    }

    internal static void Receive(ref StackDataReader reader)
    {
        if (reader.Remaining is < 5 or > 5 + ClassGumpProtocol.MaxPreviewBytes
            || reader.ReadUInt8() != ClassGumpProtocol.PreviewVersion)
            return;
        uint sequence = reader.ReadUInt32BE();

        foreach (var gump in UIManager.Gumps)
        {
            if (gump.IsDisposed || gump.ServerSerial != ClassGumpProtocol.Talents)
                continue;
            foreach (var control in gump.Children)
            {
                if (control is SanctuaryTalentScreen screen && screen._request != 0 && screen._request == sequence)
                {
                    screen.ShowDetails(reader.ReadUTF8(reader.Remaining));
                    return;
                }
            }
        }
    }

    private void Change(int index, int direction)
    {
        Select(index);
        if (direction > 0)
        {
            if (Requirement(index) is { } reason)
            {
                _message.Text = reason;
                return;
            }
        }
        else
        {
            if (_draft[index] == 0)
                return;
            if (Rank(index) == 1)
            {
                for (var i = 0; i < _draft.Length; i++)
                {
                    if (_draft[i] > 0 && _data.Skills[i].Prerequisites.Contains(index))
                    {
                        _message.Text = $"Remove the draft points from {_data.Skills[i].Name} first.";
                        return;
                    }
                }
            }
        }
        _draft[index] += direction;
        _pending += direction;
        Refresh();
    }

    private void Reset()
    {
        Array.Clear(_draft);
        _pending = 0;
        Refresh();
    }

    private void Refresh()
    {
        int remaining = _data.Points - _pending;
        _points.Text = $"{remaining} {(remaining == 1 ? "point" : "points")} left"
            + (_pending > 0 ? $"  ·  {_pending} pending" : "");
        _message.Text = "Left-click to add a point. Right-click to undo a draft point.";
        foreach (var child in _apply.Children.Concat(_reset.Children))
            child.Alpha = _pending > 0 ? 1 : 0.60f;
        for (var i = 0; i < _tiles.Length; i++)
        {
            var skill = _data.Skills[i];
            _tiles[i].Refresh(skill, Rank(i), _draft[i], _data.Level < skill.Level);
        }
        RefreshDetails();
    }

    private void Apply()
    {
        if (_pending > 0)
            Reply(ClassGumpProtocol.Apply, new string(_draft.Select(points => (char)('A' + points)).ToArray()));
    }

    private void Reply(int button, string draft = null)
    {
        GameActions.ReplyGump(_gump.LocalSerial, _gump.ServerSerial, button,
            switches: [], entries: draft == null ? [] : [Tuple.Create(ClassGumpProtocol.AllocationEntry, draft)]);
        _gump.Dispose();
    }

    private sealed class ComparisonRows : Control
    {
        private readonly int _fullWidth;
        private readonly int _currentColumn;

        public ComparisonRows(int fullWidth)
        {
            _fullWidth = fullWidth;
            _currentColumn = fullWidth - Math.Max(43, fullWidth / 5);
            Width = fullWidth;
            WantUpdateSize = false;
        }

        public void Show(string stats, int rank, bool compare, bool drafting)
        {
            Clear();
            int y = 0;

            void Row(string name, string current, string next, bool header = false)
            {
                var label = Add(new Label(name, true, TextHue, font: 1));
                var value = Add(new Label(current, true, header ? GoldHue : TextHue, font: 1));
                var preview = Add(new Label(next, true, GoldHue, font: 1));
                label.Y = y;
                value.Y = preview.Y = y;
                value.X = (compare ? _currentColumn : _fullWidth) - value.Width;
                preview.X = _fullWidth - preview.Width;

                if (value.X < label.Width + 4 || compare && preview.X < value.X + value.Width + 4)
                {
                    value.Y = preview.Y = y + label.Height;
                    value.X = (compare ? _fullWidth / 2 - 4 : _fullWidth) - value.Width;
                }
                y = Math.Max(label.Y + label.Height, value.Y + value.Height);
            }

            if (compare)
                Row("", drafting ? "Draft" : "Now", "Next", true);
            Row("Hard points", rank.ToString(), compare ? (rank + 1).ToString() : "");
            foreach (string line in stats.Split('\n'))
            {
                string[] row = line.Split('\t');
                if (row.Length is 2 or 3)
                    Row(row[0], row[1], compare && row.Length == 3 ? row[2] : "");
            }
            Height = y;
        }
    }

    private sealed class TalentTile : Control
    {
        private readonly Action<int> _change;
        private readonly Label _rank;
        private readonly Line _border;
        private readonly Control _art;

        public TalentTile(int x, int y, TalentMenuSkill skill, string tooltip, Action<int> change)
        {
            X = x;
            Y = y;
            Width = 44;
            Height = 43;
            AcceptMouseInput = true;
            CanCloseWithRightClick = false;
            WantUpdateSize = false;
            _change = change;
            SetTooltip(tooltip, 380);

            _border = Add(new Line(0, 0, Width, Height, Brass) { AcceptMouseInput = false });
            Add(new Line(1, 1, Width - 2, Height - 2, 0xFF211A1A) { AcceptMouseInput = false });
            if (skill.Icon != 0)
            {
                _art = Add(new GumpPic(0, 0, (ushort)skill.Icon, 0) { AcceptMouseInput = false });
            }
            else
            {
                _art = Add(new Label(skill.Name[..Math.Min(2, skill.Name.Length)], true, GoldHue, font: 1) { X = 12, Y = 9 });
            }
            Add(new Line(15, 27, 30, 16, 0xFF211A1A) { AcceptMouseInput = false });
            _rank = Add(new Label("", true, TextHue, font: 1) { Y = 27, AcceptMouseInput = false });
        }

        public void Refresh(TalentMenuSkill skill, int rank, int pending, bool levelLocked)
        {
            _rank.Text = rank.ToString();
            _rank.Hue = pending > 0 ? GoldHue : TextHue;
            _rank.X = 30 - _rank.Width / 2;
            _border.IsVisible = pending > 0 || skill.Learned > 0;
            _art.Alpha = levelLocked ? 0.58f : 1f;
        }

        protected override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            if (MouseIsOver && button is MouseButtonType.Left or MouseButtonType.Right)
            {
                _change(button == MouseButtonType.Left ? 1 : -1);
                Mouse.CancelDoubleClick = true;
            }
        }
    }
}
