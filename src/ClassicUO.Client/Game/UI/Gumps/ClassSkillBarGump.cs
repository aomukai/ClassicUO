// SPDX-License-Identifier: BSD-2-Clause
using System;
using System.Linq;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using Microsoft.Xna.Framework;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps;

internal static class ClassSkillIcon
{
    internal static Control Create(CombatAbility ability, int x, int y, int size, bool available = true)
    {
        if (ability == SkillBindingProtocol.Skinning)
        {
            return new StaticPic(0xEC4, 0) // Skinning knife
            {
                X = x, Y = y, Width = size, Height = size, Alpha = available ? 1f : 0.5f,
                CanMove = false, AcceptMouseInput = false
            };
        }
        if (ability == SkillBindingProtocol.Mining || ability == SkillBindingProtocol.Lumberjacking)
        {
            return new StaticPic((ushort)(ability == SkillBindingProtocol.Mining ? 0xE86 : 0xF43), 0) // Mining pick / Hatchet
            {
                X = x, Y = y, Width = size, Height = size, Alpha = available ? 1f : 0.5f,
                CanMove = false, AcceptMouseInput = false
            };
        }
        ushort graphic = ability switch
        {
            _ when ability == SkillBindingProtocol.Unsummon => ClassSkillIcons.For(CombatAbility.Teleport),
            _ when ability == SkillBindingProtocol.AnimalTaming => ClassSkillIcons.For(CombatAbility.SummonSpiritWolf),
            _ => ClassSkillIcons.For(ability)
        };
        if (graphic == 0)
        {
            return null;
        }
        var icon = new GumpPic(x, y, graphic, 0)
        {
            Width = size,
            Height = size,
            Alpha = available ? 1f : 0.5f,
            AcceptMouseInput = false,
            IsFromServer = false
        };
        return icon.IsDisposed ? null : icon;
    }
}

internal sealed class ClassSkillBarGump : Gump
{
    private const int MainHeight = 86;
    private const int Edge = 10;
    private const int HotbarCells = 2 + SkillBindingProtocol.Slots + BeltProtocol.Columns;
    private const uint Brass = 0xFF567B98;
    private const uint Wood = 0xFF1A202F;
    private const uint CellFill = 0xFF2A3548;
    private int _step, _flyoutHeight;
    private DockCell _experienceTrack;
    private Line _experienceFill;
    private (uint Total, uint Start, uint Next)? _lastExperience;
    private DockCell _weightCell;
    private Label _weightLabel;
    private (ushort Weight, ushort Max)? _lastWeight;

    // Each string draws one row of a bronze pixel icon at 2x scale.
    private static readonly (string Name, SanctuaryWindow? Window, string[] Glyph)[] Menu =
    [
        ("Character", SanctuaryWindow.Character, ["...xxx...", "..xxxxx..", "..x.x.x..", "..xxxxx..", "...xxx...", "..xxxxx..", ".xxxxxxx."]),
        ("Backpack", SanctuaryWindow.Backpack, ["...xxx...", "..x...x..", ".xxxxxxx.", ".x.....x.", ".xxxxxxx.", ".x..x..x.", ".xxxxxxx."]),
        ("Journal", SanctuaryWindow.Journal, [".xxx.xxx.", "x...x...x", "x.x.x.x.x", "x...x...x", "x.x.x.x.x", "x...x...x", ".xxx.xxx."]),
        ("Chat", null, [".xxxxxxx.", "x.......x", "x.x.x.x.x", "x.......x", ".xxxxxxx.", "...xx....", "..x......"]),
        ("Help", null, ["..xxxxx..", ".xx...xx.", ".....xx..", "....xx...", "...xx....", ".........", "...xx...."]),
        ("World Map", SanctuaryWindow.WorldMap, ["...xxx...", ".xx.x.xx.", ".x..x..x.", "xxxxxxxxx", ".x..x..x.", ".xx.x.xx.", "...xxx..."]),
        ("Options", SanctuaryWindow.Options, ["..x.x.x..", ".xxxxxxx.", "xx.....xx", ".x.xxx.x.", "xx.....xx", ".xxxxxxx.", "..x.x.x.."])
    ];

    public ClassSkillBarGump(World world) : base(world, 0, 0)
    {
        CanMove = true;
        AcceptMouseInput = false;
        LayerOrder = UILayer.Under;
        CanCloseWithRightClick = CanCloseWithEsc = WantUpdateSize = false;
        RequestUpdateContents();
    }

    public override void Update()
    {
        var profile = ProfileManager.CurrentProfile;
        IsVisible = World.InGame && profile != null && ClassCombatClient.Enabled && ClassSkillBindingsClient.Ready;
        if (!IsVisible)
            return;

        int step = Math.Clamp((Client.Game.ClientBounds.Width - 60) / HotbarCells, 23, 40);
        if (_step != step)
        {
            _step = step;
            RequestUpdateContents();
        }
        base.Update();
        if (UIManager.DraggingControl != this)
            PositionDock(profile.CombatDockOffset);
        RefreshExperience();
        RefreshWeight();
    }

    private Point DefaultPosition => new(
        Math.Max(0, (Client.Game.ClientBounds.Width - Width) / 2),
        Math.Max(0, Client.Game.ClientBounds.Height - MainHeight - Edge));

    private void PositionDock(Point offset)
    {
        Point anchor = DefaultPosition + offset;
        X = Math.Clamp(anchor.X, 0, Math.Max(0, Client.Game.ClientBounds.Width - Width));
        Y = Math.Clamp(anchor.Y - _flyoutHeight, 0, Math.Max(0, Client.Game.ClientBounds.Height - Height));
    }

    protected override void OnDragEnd(int x, int y)
    {
        if (!World.InGame || ProfileManager.CurrentProfile is not { } profile)
            return;

        PositionDock(new Point(X, Y + _flyoutHeight) - DefaultPosition);
        profile.CombatDockOffset = new Point(X, Y + _flyoutHeight) - DefaultPosition;
    }

    protected override void UpdateContents()
    {
        Clear();
        int rows = ClassBeltClient.Overflow ? BeltProtocol.MaxRows : ClassBeltClient.Expanded ? ClassBeltClient.Rows : 1;
        _flyoutHeight = (rows - 1) * 36;
        Width = HotbarCells * _step + 48;
        Height = MainHeight + _flyoutHeight;
        int y = _flyoutHeight;
        Plate(0, y, Width, MainHeight);
        int x = 8;
        SkillCell(x, y + 6, "LMB", ClassSkillBindingsClient.Left, 0, () => ClassSkillBindingsClient.TogglePanel(World));
        x += _step;
        SkillCell(x, y + 6, "RMB", ClassSkillBindingsClient.Right, 1, () => ClassSkillBindingsClient.TogglePanel(World));
        x += _step + 6;

        for (int slot = 0; slot < SkillBindingProtocol.Slots; slot++, x += _step)
            SkillCell(x, y + 6, $"F{slot + 1}", ClassSkillBindingsClient.Quick(slot), slot + 2);
        x += 6;
        if (rows > 1)
            Plate(x - 4, 0, BeltProtocol.Columns * _step + 8, _flyoutHeight + 3);
        for (int row = 0; row < rows; row++)
        for (int column = 0; column < BeltProtocol.Columns; column++)
            BeltCell(x + column * _step, y + 6 - row * 36, row, column);
        x += BeltProtocol.Columns * _step + 3;

        var expand = Add(new DockCell(x, y + 6, 19, 19, CellFill,
            rows > 1 ? "Hide extra belt rows" : "Show extra belt rows", _ => ClassBeltClient.Toggle()));
        expand.Caption(rows > 1 ? "v" : "^", 1);
        var fill = Add(new DockCell(x, y + 27, 19, 19, CellFill,
            "Fill the belt from your backpack", _ => ClassBeltClient.Send(BeltRequest.Fill)));
        fill.Caption("+", 1);

        const int stride = 34;
        int menuX = (Width - Menu.Length * stride) / 2;
        int summonWidth = Math.Min(32, (menuX - 8 - 3) / 4);
        int summonStride = summonWidth + 1;
        if (ClassSkillBindingsClient.Summons is { } summons && ClassSkillBindingsClient.Class == DiabloClass.Necromancer)
        {
            int width = summons.Golem.HasValue ? summonWidth : 32;
            int spacing = width + 1;
            SummonCell(8, y + 49, CombatAbility.RaiseSkeleton, summons.Warriors, "Skeletal Warriors", width);
            SummonCell(8 + spacing, y + 49, CombatAbility.RaiseSkeletalMage, summons.Mages, "Skeletal Mages", width);
            SummonCell(8 + 2 * spacing, y + 49, CombatAbility.Revive, summons.Revives, "Revives", width);
            if (summons.Golem is { } golem)
            {
                bool active = golem != CombatAbility.None;
                SummonCell(8 + 3 * spacing, y + 49, active ? golem : CombatAbility.ClayGolem, active ? (byte)1 : (byte)0,
                    active ? CombatProtocol.Label(golem) : "Golem", width);
            }
        }
        else if (ClassSkillBindingsClient.DruidSummons is { } druid && ClassSkillBindingsClient.Class == DiabloClass.Druid)
        {
            int width = druid.Grizzlies.HasValue ? summonWidth : 32;
            int spacing = width + 1;
            SummonCell(8, y + 49, CombatAbility.Raven, druid.Ravens, "Ravens", width);
            SummonCell(8 + spacing, y + 49, CombatAbility.SummonSpiritWolf, druid.SpiritWolves, "Spirit Wolves", width);
            SummonCell(8 + 2 * spacing, y + 49, CombatAbility.SummonDireWolf, druid.DireWolves, "Dire Wolves", width);
            if (druid.Grizzlies is { } bears)
                SummonCell(8 + 3 * spacing, y + 49, CombatAbility.SummonGrizzly, bears, "Grizzly", width);
        }
        else if (ClassSkillBindingsClient.WarlockSummons is { } warlock && ClassSkillBindingsClient.Class == DiabloClass.Warlock)
        {
            SummonCell(8, y + 49, CombatAbility.SummonGoatman, warlock.LesserDaemons, "Lesser Daemons", summonWidth);
            SummonCell(8 + summonStride, y + 49, CombatAbility.SummonTainted, warlock.Succubi, "Succubi", summonWidth);
            SummonCell(8 + 2 * summonStride, y + 49, CombatAbility.SummonDefiler, warlock.Defilers, "Defilers", summonWidth);
            SummonCell(8 + 3 * summonStride, y + 49, CombatAbility.BindDemon, warlock.BoundDemons, "Bound Demons", summonWidth);
        }
        for (int i = 0; i < Menu.Length; i++)
        {
            var (name, window, glyph) = Menu[i];
            string tooltip = window is { } destination ? $"{name} · {SanctuaryMenu.Shortcut(destination)}" : name;
            var cell = Add(new DockCell(menuX + i * stride, y + 49, 29, 24, CellFill,
                tooltip, _ => OpenMenu(name, window)));
            cell.Icon(glyph);
        }

        const int weightWidth = 60;
        _weightCell = Add(new DockCell(Width - 8 - weightWidth, y + 49, weightWidth, 24, CellFill, "Carried weight"));
        _weightLabel = _weightCell.Add(new Label("--/--", true, 0x0035, font: 1) { Y = 4 });
        _weightLabel.X = (_weightCell.Width - _weightLabel.Width) / 2;

        _experienceTrack = Add(new DockCell(9, y + 77, Width - 18, 5, 0xFF211A1C, "Experience"));
        _experienceFill = _experienceTrack.Add(new Line(0, 0, 0, 5, 0xFF639AD0) { AcceptMouseInput = false });
        _lastExperience = null;
        _lastWeight = null;
    }

    private void Plate(int x, int y, int width, int height)
    {
        Add(new Line(x, y, width, height, Brass) { AcceptMouseInput = true, CanMove = true });
        Add(new Line(x + 1, y + 1, width - 2, height - 2, Wood) { AcceptMouseInput = true, CanMove = true });
    }

    // Leave the world clickable beside the expanded portion of the belt.
    public override bool Contains(int x, int y) =>
        y >= _flyoutHeight || x >= 16 + (2 + SkillBindingProtocol.Slots) * _step
            && x < 24 + HotbarCells * _step;

    private void SummonCell(int x, int y, CombatAbility ability, byte count, string name, int width = 32)
    {
        var cell = Add(new DockCell(x, y, width, 24, CellFill, $"{name} · {count} alive"));
        var label = cell.Add(new Label(count.ToString(), true, 0x0035, font: 1) { Y = 4 });
        label.X = cell.Width - label.Width - 2;
        int iconSize = Math.Min(16, label.X - 3);
        if (iconSize > 0 && ClassSkillIcon.Create(ability, 2, (cell.Height - iconSize) / 2, iconSize, count > 0) is { } icon)
            cell.Add(icon);
    }

    private void SkillCell(int x, int y, string key, CombatAbility ability, int slot, Action action = null)
    {
        bool available = ability != CombatAbility.None && ClassSkillBindingsClient.Available(ability);
        bool lowMana = available && ClassSkillBindingsClient.LowMana(slot);
        string name = ability == CombatAbility.None ? "Unassigned" : SkillBindingProtocol.Label(ability);
        string hint = action != null ? "Click to open bindings." : "Aim at the world and press the key. Press S to assign.";
        if (ability == SkillBindingProtocol.Skinning)
            hint = "Press the key, then choose a nearby corpse.";
        if (ability == SkillBindingProtocol.Unsummon)
            hint = "Press the key, then click one of your summons.";
        if (ability == SkillBindingProtocol.Mining)
            hint = "Press the key, then choose where to mine.";
        if (ability == SkillBindingProtocol.Lumberjacking)
            hint = "Press the key, then choose a tree to chop.";
        if (lowMana)
            hint = "Not enough mana.\n" + hint;
        var cell = Add(new DockCell(x, y, _step - 2, 40, lowMana ? 0xFF28204F : available ? CellFill : 0xFF262629,
            $"{key} · {name}\n{hint}", action == null ? null : _ => action()));
        cell.Caption(key, 0);
        int iconSize = Math.Min(_step - 4, 24);
        var icon = ClassSkillIcon.Create(ability, (cell.Width - iconSize) / 2, 15, iconSize, available);
        if (icon != null)
        {
            if (lowMana && icon is GumpPic spellIcon)
                spellIcon.Hue = 0x0021;
            cell.Add(icon);
        }
        else
            cell.Caption(ability == CombatAbility.None ? "–" : name[..Math.Min(3, name.Length)], 18);
    }

    private void BeltCell(int x, int y, int row, int column)
    {
        int index = row * BeltProtocol.Columns + column;
        var potion = ClassBeltClient.Get(index);
        bool locked = row >= ClassBeltClient.Rows;
        string hint = locked ? "Inactive overflow. Right-click to return to backpack."
            : potion.Serial == 0 ? "Click to load a potion or scroll from your backpack."
            : potion.Kind == RestorationKind.TeleportScroll ? "Aim at the world and use the column key. Right-click to return."
            : "Click to use. Right-click to return to backpack.";
        string tooltip = potion.Serial == 0 ? hint : $"{PotionName(potion)}\n{hint}";
        var cell = Add(new DockCell(x, y, _step - 2, row == 0 ? 40 : 34,
            locked ? 0xFF282626 : CellFill, tooltip, button =>
            {
                if (button == MouseButtonType.Right)
                    ClassBeltClient.Send(BeltRequest.Remove, index);
                else if (!locked && ClassBeltClient.Ready && ClassBeltClient.Alive)
                    ClassBeltClient.Send(potion.Serial == 0 ? BeltRequest.Load : BeltRequest.Use, index);
            }));
        if (row == 0)
            cell.Caption((column + 1).ToString(), 0);
        if (potion.Serial != 0)
        {
            var art = new StaticPic(potion.Graphic, potion.Hue) { AcceptMouseInput = false, Alpha = locked ? 0.45f : 1f };
            art.X = (cell.Width - art.Width) / 2;
            art.Y = (row == 0 ? 26 : 17) - art.Height / 2;
            cell.Add(art);
        }
        else if (row == 0)
            cell.Caption("+", 18);
    }

    private void RefreshExperience()
    {
        var experience = ClassStatsClient.Experience;
        if (_experienceTrack == null || _lastExperience == experience)
            return;
        _lastExperience = experience;
        if (experience is not { } xp)
            return;

        bool maximum = ClassStatsClient.Get(StatField.Level) == 99;
        double fraction = maximum ? 1 : xp.Next > xp.Start ? Math.Clamp(((long)xp.Total - xp.Start) / (double)(xp.Next - xp.Start), 0, 1) : 0;
        _experienceFill.Width = (int)(_experienceTrack.Width * fraction);
        _experienceTrack.SetTooltip(maximum ? $"{xp.Total:N0} XP · Maximum level" : $"{xp.Total:N0} / {xp.Next:N0} XP");
    }

    private void RefreshWeight()
    {
        var weight = (Weight: World.Player.Weight, Max: World.Player.WeightMax);
        if (_weightCell == null || _lastWeight == weight)
            return;
        _lastWeight = weight;
        bool full = weight.Max != 0 && weight.Weight >= weight.Max;
        _weightLabel.Text = weight.Max == 0 ? "--/--" : $"{weight.Weight}/{weight.Max}";
        _weightLabel.X = (_weightCell.Width - _weightLabel.Width) / 2;
        _weightLabel.Hue = full ? (ushort)0x0021 : (ushort)0x0035;
        _weightCell.SetTooltip(full
            ? $"Carried weight · {weight.Weight} / {weight.Max}\nHeavier items cannot be picked up."
            : $"Carried weight · {weight.Weight} / {weight.Max}");
    }

    private void OpenMenu(string name, SanctuaryWindow? window)
    {
        if (window is { } destination)
            SanctuaryMenu.Toggle(World, destination);
        else if (name == "Chat")
            GameActions.OpenChat(World);
        else
            GameActions.OpenHelp(World);
    }

    private sealed class DockCell : Control
    {
        private readonly Action<MouseButtonType> _action;
        public DockCell(int x, int y, int width, int height, uint fill, string tooltip, Action<MouseButtonType> action = null)
        {
            X = x; Y = y; Width = width; Height = height;
            WantUpdateSize = false;
            AcceptMouseInput = true;
            _action = action;
            Add(new Line(0, 0, width, height, fill) { AcceptMouseInput = false });
            SetTooltip(tooltip);
        }

        public void Caption(string text, int y)
        {
            var label = Add(new Label(text, true, 0x0035, font: 1) { Y = y });
            label.X = (Width - label.Width) / 2;
        }

        public void Icon(string[] rows)
        {
            int x = (Width - rows[0].Length * 2) / 2;
            int y = (Height - rows.Length * 2) / 2;
            for (int row = 0; row < rows.Length; row++)
            {
                for (int start = 0; start < rows[row].Length; start++)
                {
                    if (rows[row][start] != 'x')
                        continue;
                    int end = start + 1;
                    while (end < rows[row].Length && rows[row][end] == 'x')
                        end++;
                    Add(new Line(x + start * 2, y + row * 2, (end - start) * 2, 2, 0xFF86BADD) { AcceptMouseInput = false });
                    start = end - 1;
                }
            }
        }

        protected override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            if (MouseIsOver && button is MouseButtonType.Left or MouseButtonType.Right)
            {
                _action?.Invoke(button);
                Mouse.CancelDoubleClick = true;
            }
        }
    }
    private static string PotionName(ClassBeltClient.Cell potion)
    {
        string strength = potion.Tier switch { 1 => "Minor ", 2 => "Light ", 4 => "Greater ", 5 => "Super ", _ => "" };
        return potion.Kind switch
        {
            RestorationKind.TeleportScroll => "Teleport scroll",
            RestorationKind.IdentifyScroll => "Identify scroll",
            RestorationKind.TownPortalScroll => "Town Portal scroll",
            RestorationKind.CombatBuff => potion.Tier switch
            { 1 => "Second Wind potion", 2 => "Deep Wounds potion", 3 => "Magical Penetration potion", 4 => "Stealing potion", 5 => "Protection potion", _ => "Combat potion" },
            RestorationKind.Rejuvenation => potion.Tier == 2 ? "Full Rejuvenation potion" : "Rejuvenation potion",
            RestorationKind.InstantHealing => "Instant Heal potion",
            RestorationKind.InstantMana => "Instant Recharge potion",
            _ => $"{strength}{potion.Kind} potion"
        };
    }
}

internal sealed class ClassSkillsPanelGump : Gump
{
    private int _page;
    public ClassSkillsPanelGump(World world) : base(world, 0, 0)
    { X = 80; Y = 130; CanMove = true; CanCloseWithRightClick = false; RequestUpdateContents(); }
    public CombatAbility? Hovered
    {
        get
        {
            foreach (var child in Children)
            { if (child is SkillRow { MouseIsOver: true } row) { return row.Ability; } }
            return null;
        }
    }
    protected override void UpdateContents()
    {
        foreach (var child in Children.ToArray()) { child.Dispose(); }
        var skills = Enum.GetValues<CombatAbility>().Prepend(SkillBindingProtocol.Lumberjacking).Prepend(SkillBindingProtocol.Mining)
            .Prepend(SkillBindingProtocol.Unsummon).Prepend(SkillBindingProtocol.Skinning).Prepend(SkillBindingProtocol.AnimalTaming)
            .Where(a => a != CombatAbility.None && ClassSkillBindingsClient.Available(a)).Append(CombatAbility.None).ToArray();
        int pageSize = Math.Clamp((Client.Game.ClientBounds.Height - 179) / 38, 1, 10);
        _page = Math.Clamp(_page, 0, (skills.Length - 1) / pageSize);
        var visible = skills.Skip(_page * pageSize).Take(pageSize).ToArray();
        int height = 169 + visible.Length * 38;
        Y = Math.Clamp(Y, 0, Math.Max(0, Client.Game.ClientBounds.Height - height));
        Add(new AlphaBlendControl(0.95f) { Width = 400, Height = height, AcceptMouseInput = false });
        Add(new Label("Skills — S to close", true, 0x35) { X = 14, Y = 10, AcceptMouseInput = false });
        Add(new Label("Hover + F1–F12: assign shortcut", true, 0x481) { X = 14, Y = 36, AcceptMouseInput = false });
        Add(new Label("Left / right click: bind mouse button", true, 0x481) { X = 14, Y = 57, AcceptMouseInput = false });
        for (int i = 0; i < visible.Length; i++) { Add(new SkillRow(visible[i], 86 + i * 38)); }
        if (_page > 0) { Add(new Button(3001, 0x15E3, 0x15E7) { X = 14, Y = height - 76, ButtonAction = ButtonAction.Activate }); }
        if ((_page + 1) * pageSize < skills.Length) { Add(new Button(3002, 0x15E1, 0x15E5) { X = 340, Y = height - 76, ButtonAction = ButtonAction.Activate }); }
        Add(new Label($"Page {_page + 1}", true, 0x481) { X = 150, Y = height - 72, AcceptMouseInput = false });
        AddBinding("L", ClassSkillBindingsClient.Left, 14, height - 43);
        AddBinding("R", ClassSkillBindingsClient.Right, 201, height - 43);
        Width = 400; Height = height;
    }
    private void AddBinding(string side, CombatAbility ability, int x, int y)
    {
        var icon = ClassSkillIcon.Create(ability, x, y, 27,
            ClassSkillBindingsClient.Available(ability));
        if (icon != null)
        {
            Add(icon);
        }
        Add(new Label($"{side}: {CombatProtocol.Label(ability)}", true, 0x35, maxwidth: 150)
        { X = x + 32, Y = y + 4, AcceptMouseInput = false });
    }
    public override void OnButtonClick(int buttonID)
    {
        if (buttonID is 3001 or 3002) { _page += buttonID == 3001 ? -1 : 1; RequestUpdateContents(); }
    }
    private sealed class SkillRow : Control
    {
        public CombatAbility Ability { get; }
        public SkillRow(CombatAbility ability, int y)
        {
            Ability = ability; X = 14; Y = y; Width = 370; Height = 34; AcceptMouseInput = true; WantUpdateSize = false;
            Add(new Line(0, 0, Width, Height, 0xFF504638) { AcceptMouseInput = false });
            var icon = ClassSkillIcon.Create(ability, 4, 2, 30);
            if (icon != null)
            {
                Add(icon);
            }
            Add(new Label(ability == CombatAbility.None ? "Clear binding" : SkillBindingProtocol.Label(ability), true, 0x481)
            { X = 41, Y = 6, AcceptMouseInput = false });
            SetTooltip(ability == SkillBindingProtocol.Unsummon ? "Hover and press F1–F12 to assign. Press that key, then click one of your summoned creatures." :
                ability == SkillBindingProtocol.Mining ? "Hover and press F1–F12 to assign. Press that key, then choose where to mine; a mining pick is required." :
                ability == SkillBindingProtocol.Lumberjacking ? "Hover and press F1–F12 to assign. Press that key, then choose a tree to chop; an axe is required." :
                ability == SkillBindingProtocol.AnimalTaming ? "Hover and press F1–F12 to assign. Press that key to choose an animal." :
                ClassAbilities.SkeletonSummon(ability) ? "Summons beside you. Hover and press F1–F12 to assign; click to bind a mouse button." :
                "Hover and press F1–F12 to assign; left/right click to bind that mouse button.");
        }
        protected override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            if (!SkillBindingProtocol.IsUtility(Ability) && MouseIsOver && button is MouseButtonType.Left or MouseButtonType.Right)
            {
                ClassSkillBindingsClient.Send(button == MouseButtonType.Left ? SkillBindingRequest.Left : SkillBindingRequest.Right, ability: Ability);
                Mouse.CancelDoubleClick = true;
            }
            base.OnMouseUp(x, y, button);
        }
    }
}
