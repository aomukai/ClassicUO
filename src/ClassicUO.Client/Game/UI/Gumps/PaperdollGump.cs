// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Renderer;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Xml;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps
{
    internal class PaperDollGump : TextContainerGump
    {
        private const int SheetWidth = 612, SheetHeight = 408;
        private bool _isMinimized;
        private Point _sheetViewport;
        private PaperDollInteractable _paperDollInteractable;
        private SanctuaryBackdrop _sheet;
        private SanctuaryCharacterStats _companionStats;
        private SanctuarySheetButton _minimizedSheet;
        private GumpPic _picBase;
        private readonly List<EquipmentSlot> _slots = new List<EquipmentSlot>();
        private Label _titleLabel;
        private Label _earnedTitleLabel;
        private AlphaBlendControl _earnedTitleBackground;
        private string _paperdollTitle;
        private GumpPic _virtueMenuPic;
        private SanctuarySheetButton _movementModeBtn;
        private string _movementCaption;

        public PaperDollGump(World world) : base(world, 0, 0)
        {
            CanMove = true;
            CanCloseWithRightClick = true;
        }

        public PaperDollGump(World world, uint serial, bool canLift) : this(world)
        {
            LocalSerial = serial;
            CanLift = canLift;
            BuildGump();
        }

        public override GumpType GumpType => GumpType.PaperDoll;

        public bool IsMinimized
        {
            get => _isMinimized;
            set
            {
                if (_isMinimized != value)
                {
                    _isMinimized = value;

                    if (_sheet != null)
                    {
                        foreach (Control child in Children)
                            child.IsVisible = !value;

                        _minimizedSheet.IsVisible = value;
                        Width = value ? _minimizedSheet.Width : SheetWidth;
                        Height = value ? _minimizedSheet.Height : SheetHeight;
                        UpdateTitle(_paperdollTitle);
                        FitSheet();
                        return;
                    }

                    _picBase.Graphic = value
                        ? (ushort)0x7EE
                        : (ushort)(0x07d0 + (LocalSerial == World.Player ? 0 : 1));

                    foreach (Control c in Children)
                    {
                        c.IsVisible = !value;
                    }

                    _picBase.IsVisible = true;
                    if (_titleLabel != null) { UpdateTitle(_paperdollTitle); }
                    WantUpdateSize = true;
                }
            }
        }

        public bool CanLift { get; set; }

        public override void Dispose()
        {
            UIManager.SavePosition(LocalSerial, Location);

            Clear();
            base.Dispose();
        }

        private void BuildGump()
        {
            bool companion = CanLift && World.Player?.SanctuaryStoryCompanion == LocalSerial;
            if (LocalSerial == World.Player || companion)
            {
                BuildCharacterSheet(companion);
                return;
            }

            Add(_picBase = new GumpPic(0, 0, 0x07d1, 0));
            _picBase.MouseDoubleClick += _picBase_MouseDoubleClick;
            var profile = Add(new GumpPic(25, 196, 0x07D2, 0));
            profile.MouseDoubleClick += Profile_MouseDoubleClickEvent;
            Add(new Button((int)Buttons.Status, 0x07eb, 0x07ec, 0x07ed)
            {
                X = 185, Y = 233, ButtonAction = ButtonAction.Activate
            });
            Add(_virtueMenuPic = new GumpPic(80, 4, 0x0071, 0));
            _virtueMenuPic.MouseDoubleClick += VirtueMenu_MouseDoubleClickEvent;
            AddEquipment(2, 162, 70, 8, 19);

            _titleLabel = Add(new Label("", false, 0x0386, 185, font: 1) { X = 39, Y = 262 });
            _earnedTitleBackground = Add(new AlphaBlendControl(0.9f)
            { X = 16, Y = 256, Width = 230, Height = 50, IsVisible = false, AcceptMouseInput = false });
            _earnedTitleLabel = Add(new Label("", true, 0x0481, 218, font: 1)
            { X = 22, Y = 262, IsVisible = false, AcceptMouseInput = false });
            RequestUpdateContents();
        }

        private void BuildCharacterSheet(bool companion)
        {
            Width = SheetWidth;
            Height = SheetHeight;
            WantUpdateSize = false;
            _sheet = Add(new SanctuaryBackdrop("character-frame", SheetWidth, SheetHeight));
            var mobile = World.Mobiles.Get(LocalSerial);
            _minimizedSheet = Add(new SanctuarySheetButton(0, 0, 126, companion ? mobile?.Name ?? "Companion" : "Character", () => IsMinimized = false)
            { IsVisible = false, CanMove = true });
            _titleLabel = Add(new Label(mobile?.Name ?? "", true, 0x0481, 447, font: 0) { X = 28, Y = 13 });
            _earnedTitleLabel = Add(new Label("", true, 0x0481, 447, font: 0)
            { X = 28, Y = 13, IsVisible = false });
            Add(new SanctuarySheetButton(483, 17, 53, "Fold", () => IsMinimized = true));
            Add(new SanctuarySheetButton(543, 17, 53, "Close", Dispose));

            Add(new Label("Equipment", true, 0x0481, font: 0) { X = 23, Y = 70 });
            Add(new Line(22, 90, 190, 1, 0xFF406989) { AcceptMouseInput = false });
            Add(new Line(226, 70, 1, 278, 0xFF35516D) { AcceptMouseInput = false });
            AddEquipment(22, 194, 107, 29, 85);

            if (companion)
            {
                _companionStats = Add(new SanctuaryCharacterStats(World, LocalSerial) { Width = SheetWidth, Height = 356 });
                Add(new Line(22, 358, 568, 1, 0xFF35516D) { AcceptMouseInput = false });
                if (mobile?.FindItemByLayer(Layer.Backpack) != null)
                    AddSheetButton(22, 369, 83, "Backpack", Buttons.Backpack).SetTooltip("Open this companion's backpack or drop an item here.");
                RequestUpdateContents();
                return;
            }

            if (World.ClientFeatures.PaperdollBooks)
            {
                Add(new SanctuarySheetButton(22, 306, 86, "Abilities", () => GameActions.OpenAbilitiesBook(World)));
                if (Client.Game.UO.Version >= ClientVersion.CV_7000)
                    Add(new SanctuarySheetButton(124, 306, 88, "Racial", OpenRacialAbilities));
            }
            AddSheetButton(22, 332, 86, "Profile", Buttons.Profile);
            AddSheetButton(124, 332, 88, "Buffs", Buttons.Buffs);

            Add(new SanctuaryCharacterStats(World) { Width = SheetWidth, Height = 356 });
            AddSheetButton(432, 332, 77, "Log Out", Buttons.LogOut);
            Add(new Line(22, 358, 568, 1, 0xFF35516D) { AcceptMouseInput = false });
            AddSheetButton(22, 369, 69, "Backpack", Buttons.Backpack).SetTooltip("Open your backpack or drop an item here.");
            AddSheetButton(96, 369, 53, "Class", Buttons.Skills);
            AddSheetButton(154, 369, 56, "Skills", Buttons.Quests);
            AddSheetButton(215, 369, 65, "Journal", Buttons.AvatarJournal, primary: true);
            AddSheetButton(285, 369, 55, "Party", Buttons.Party);
            AddSheetButton(345, 369, 53, "Guild", Buttons.Guild);
            AddSheetButton(403, 369, 61, "Options", Buttons.Options);
            _movementModeBtn = AddSheetButton(469, 369, 51, "Run", Buttons.MovementToggle);
            RequestUpdateContents();
        }

        internal void SetCompanionStats(CompanionEquipmentStyle style, int[] values, CompanionSkillStat[] skills, bool includesSkills) =>
            _companionStats?.SetCompanionStats(style, values, skills, includesSkills);

        private void FitSheet()
        {
            var bounds = Client.Game.ClientBounds;
            _sheetViewport = new Point(bounds.Width, bounds.Height);
            X = Math.Clamp(X, 0, Math.Max(0, _sheetViewport.X - Width));
            Y = Math.Clamp(Y, 0, Math.Max(0, _sheetViewport.Y - Height));
        }

        protected override void OnDragEnd(int x, int y)
        {
            base.OnDragEnd(x, y);
            if (_sheet != null)
                FitSheet();
        }

        private SanctuarySheetButton AddSheetButton(int x, int y, int width, string caption, Buttons action, bool primary = false) =>
            Add(new SanctuarySheetButton(x, y, width, caption, () => OnButtonClick((int)action), primary));

        private void AddEquipment(int left, int right, int y, int bodyX, int bodyY)
        {
            _slots.Clear();
            Layer[] leftLayers = [Layer.Helmet, Layer.Earrings, Layer.Necklace, Layer.Ring, Layer.Bracelet,
                Layer.Tunic, Layer.OneHanded, Layer.TwoHanded, Layer.Talisman];
            Layer[] rightLayers = [Layer.Robe, Layer.Gloves, Layer.Pants, Layer.Arms, Layer.Cloak, Layer.Shoes];
            for (int i = 0; i < leftLayers.Length; i++)
                _slots.Add(Add(new EquipmentSlot(0, left, y + 21 * i, leftLayers[i], this)));
            for (int i = 0; i < rightLayers.Length; i++)
                _slots.Add(Add(new EquipmentSlot(0, right, y + 21 * i, rightLayers[i], this)));
            if (_sheet != null)
                _slots.Add(Add(new EquipmentSlot(0, right, y + 21 * rightLayers.Length, Layer.Torso, this)));
            _paperDollInteractable = Add(new PaperDollInteractable(bodyX, bodyY, LocalSerial, this));
        }

        private void OpenRacialAbilities()
        {
            var gump = UIManager.GetGump<RacialAbilitiesBookGump>();
            if (gump == null)
                UIManager.Add(new RacialAbilitiesBookGump(World, 100, 100));
            else
                gump.BringOnTop();
        }

        private void _picBase_MouseDoubleClick(object sender, MouseDoubleClickEventArgs e)
        {
            if (e.Button == MouseButtonType.Left && IsMinimized)
            {
                IsMinimized = false;
            }
        }

        public void UpdateTitle(string text)
        {
            _paperdollTitle = text;
            string earned = CharacterTitlesClient.Text(LocalSerial);
            bool custom = earned != null;
            _titleLabel.Text = FormatTitle(text ?? World.Mobiles.Get(LocalSerial)?.Name ?? "");
            _titleLabel.IsVisible = !custom && !IsMinimized;
            _earnedTitleLabel.Text = earned ?? "";
            _earnedTitleLabel.IsVisible = custom && !IsMinimized;
            if (_earnedTitleBackground != null)
            {
                _earnedTitleBackground.IsVisible = _earnedTitleLabel.IsVisible;
                _earnedTitleBackground.Height = Math.Max(50, _earnedTitleLabel.Height + 12);
            }
            WantUpdateSize = _sheet == null;
        }

        private static string FormatTitle(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            int marker = text.LastIndexOf(" Level ", StringComparison.Ordinal);
            if (marker > 0)
            {
                ReadOnlySpan<char> progression = text.AsSpan(marker + 7);
                int separator = progression.IndexOf(' ');
                if (separator > 0
                    && int.TryParse(progression[..separator], out int level) && level > 0
                    && DiabloClasses.TryFromDisplayName(progression[(separator + 1)..], out _))
                {
                    return text[..marker] + "\n" + text[(marker + 1)..];
                }
            }

            return text;
        }

        private void VirtueMenu_MouseDoubleClickEvent(object sender, MouseDoubleClickEventArgs args)
        {
            if (args.Button == MouseButtonType.Left)
            {
                GameActions.ReplyGump(
                    World.Player,
                    0x000001CD,
                    0x00000001,
                    new[] { LocalSerial },
                    new Tuple<ushort, string>[0]
                );
            }
        }

        private void Profile_MouseDoubleClickEvent(object o, MouseDoubleClickEventArgs args)
        {
            if (args.Button == MouseButtonType.Left)
            {
                GameActions.RequestProfile(LocalSerial);
            }
        }

        private void OpenPartyManifest()
        {
            PartyGump party = UIManager.GetGump<PartyGump>();
            if (party == null)
            {
                int x = Client.Game.ClientBounds.Width / 2 - 272;
                int y = Client.Game.ClientBounds.Height / 2 - 240;
                UIManager.Add(new PartyGump(World, x, y, World.Party.CanLoot));
            }
            else
                party.BringOnTop();
        }

        public override void Update()
        {
            if (IsDisposed)
            {
                return;
            }

            Mobile mobile = World.Mobiles.Get(LocalSerial);
            if (mobile is { IsDestroyed: true } || _companionStats != null
                && (mobile == null || !CanLift || World.Player?.SanctuaryStoryCompanion != LocalSerial))
            {
                Dispose();
                return;
            }

            if (_sheet != null)
            {
                var bounds = Client.Game.ClientBounds;
                if (_sheetViewport.X != bounds.Width || _sheetViewport.Y != bounds.Height)
                    FitSheet();
            }

            if (_movementModeBtn != null)
            {
                string caption = ClassCombatClient.Enabled
                    ? (ClassCombatClient.Running ? "Run" : "Walk")
                    : (World.Player.InWarMode ? "War" : "Peace");
                if (_movementCaption != caption)
                {
                    _movementCaption = caption;
                    _movementModeBtn.SetCaption(caption);
                    _movementModeBtn.SetTooltip(ClassCombatClient.Enabled
                        ? "Toggle walk or run. Running disables defense and blocking during moving steps."
                        : "Toggle war mode.");
                }
            }

            base.Update();

            if (_paperDollInteractable != null && (CanLift || LocalSerial == World.Player.Serial))
            {
                bool force_false =
                    SelectedObject.Object is Item item
                    && (item.Layer == Layer.Backpack || item.ItemData.IsContainer);

                if (
                    _paperDollInteractable.HasFakeItem && !Client.Game.UO.GameCursor.ItemHold.Enabled
                    || force_false
                )
                {
                    _paperDollInteractable.SetFakeItem(false);
                }
                else if (
                    !_paperDollInteractable.HasFakeItem
                    && Client.Game.UO.GameCursor.ItemHold.Enabled
                    && !Client.Game.UO.GameCursor.ItemHold.IsFixedPosition
                    && UIManager.MouseOverControl?.RootParent == this
                )
                {
                    if (Client.Game.UO.GameCursor.ItemHold.ItemData.AnimID != 0
                        && !BeltLanternGraphics.Matches(Client.Game.UO.GameCursor.ItemHold.Graphic))
                    {
                        if (
                            mobile != null
                            && mobile.FindItemByLayer(
                                (Layer)Client.Game.UO.GameCursor.ItemHold.ItemData.Layer
                            ) == null
                        )
                        {
                            _paperDollInteractable.SetFakeItem(true);
                        }
                    }
                }
            }
        }

        protected override void OnMouseExit(int x, int y)
        {
            _paperDollInteractable?.SetFakeItem(false);
        }

        // A shield-hand book and a two-handed weapon both occupy Layer.TwoHanded. Let the
        // request through so the server can validate class pairing; ordinary shields and
        // invalid combinations remain blocked here and are still rejected by the server.
        private static bool AllowsOffHandBookDrop(Item occupied)
        {
            var held = Client.Game.UO.GameCursor.ItemHold;

            if (held.EquipLayer != Layer.TwoHanded || occupied.Layer != Layer.TwoHanded)
            {
                return false;
            }

            return PaperdollBookGraphics.PairsOffHandBook(
                held.Graphic, held.ItemData.IsWeapon, occupied.Graphic, occupied.ItemData.IsWeapon
            );
        }

        protected override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            if (button == MouseButtonType.Left && World.InGame)
            {
                Mobile container = World.Mobiles.Get(LocalSerial);
                if (container == null)
                    return;

                if (Client.Game.UO.GameCursor.ItemHold.Enabled)
                {
                    if (CanLift || LocalSerial == World.Player.Serial)
                    {
                        if (
                            SelectedObject.Object is Item item
                            && (item.Layer == Layer.Backpack || item.ItemData.IsContainer)
                        )
                        {
                            GameActions.DropItem(
                                Client.Game.UO.GameCursor.ItemHold.Serial,
                                0xFFFF,
                                0xFFFF,
                                0,
                                item.Serial
                            );

                            Mouse.CancelDoubleClick = true;
                        }
                        else
                        {
                            if (Client.Game.UO.GameCursor.ItemHold.ItemData.IsWearable)
                            {
                                Item equipment = container.FindItemByLayer(
                                    Client.Game.UO.GameCursor.ItemHold.EquipLayer
                                );

                                if (equipment == null || AllowsOffHandBookDrop(equipment))
                                {
                                    GameActions.Equip(World,
                                        LocalSerial != World.Player ? container : World.Player
                                    );
                                    Mouse.CancelDoubleClick = true;
                                }
                            }
                        }
                    }
                }
                else if (SelectedObject.Object is Item item)
                {
                    if (World.TargetManager.IsTargeting)
                    {
                        World.TargetManager.Target(item.Serial);
                        Mouse.CancelDoubleClick = true;
                        Mouse.LastLeftButtonClickTime = 0;

                        if (World.TargetManager.TargetingState == CursorTarget.SetTargetClientSide)
                        {
                            UIManager.Add(new InspectorGump(World, item));
                        }
                    }
                    else if (!World.DelayedObjectClickManager.IsEnabled)
                    {
                        Point off = Mouse.LDragOffset;

                        World.DelayedObjectClickManager.Set(
                            item.Serial,
                            Mouse.Position.X - off.X - ScreenCoordinateX,
                            Mouse.Position.Y - off.Y - ScreenCoordinateY,
                            Time.Ticks + Mouse.MOUSE_DELAY_DOUBLE_CLICK
                        );
                    }
                }
            }
            else
            {
                base.OnMouseUp(x, y, button);
            }
        }

        public override void Save(XmlTextWriter writer)
        {
            base.Save(writer);

            writer.WriteAttributeString("isminimized", IsMinimized.ToString());
        }

        public override void Restore(XmlElement xml)
        {
            base.Restore(xml);

            if (LocalSerial == World.Player)
            {
                BuildGump();

                //GameActions.DoubleClick(0x8000_0000 | LocalSerial);
                Client.Game.GetScene<GameScene>()?.DoubleClickDelayed(LocalSerial);

                IsMinimized = bool.TryParse(xml.GetAttribute("isminimized"), out bool minimized) && minimized;
            }
            else
            {
                Dispose();
            }
        }

        protected override void UpdateContents()
        {
            Mobile mobile = World.Mobiles.Get(LocalSerial);

            if (mobile != null && mobile.Title != _paperdollTitle)
            {
                UpdateTitle(mobile.Title);
            }

            _paperDollInteractable.RequestUpdate();

            if (mobile != null)
            {
                for (int i = 0; i < _slots.Count; i++)
                {
                    int idx = (int)_slots[i].Layer;

                    _slots[i].LocalSerial = mobile.FindItemByLayer((Layer)idx)?.Serial ?? 0;
                }
            }
        }

        public override void OnButtonClick(int buttonID)
        {
            if (
                Client.Game.UO.GameCursor.ItemHold.Enabled
                && !Client.Game.UO.GameCursor.ItemHold.IsFixedPosition
            )
            {
                if ((Buttons)buttonID == Buttons.Backpack && World.Mobiles.Get(LocalSerial)?.FindItemByLayer(Layer.Backpack) is Item backpack)
                    GameActions.DropItem(Client.Game.UO.GameCursor.ItemHold.Serial, 0xFFFF, 0xFFFF, 0, backpack.Serial);
                else
                    OnMouseUp(0, 0, MouseButtonType.Left);

                return;
            }

            switch ((Buttons)buttonID)
            {
                case Buttons.Help:
                    GameActions.OpenHelp(World);

                    break;

                case Buttons.Options:
                    GameActions.OpenSettings(World);

                    break;

                case Buttons.LogOut:
                    Client.Game.GetScene<GameScene>()?.RequestQuitGame();

                    break;

                case Buttons.Journal:
                    GameActions.OpenJournal(World);

                    break;

                case Buttons.Quests:
                    GameActions.OpenSkills(World);

                    break;

                case Buttons.Skills:
                    GameActions.Say("[Class");

                    break;

                case Buttons.Guild:
                    GameActions.OpenGuildGump(World);

                    break;

                case Buttons.MovementToggle:
                    if (ClassCombatClient.Enabled)
                        ClassCombatClient.ToggleMovement();
                    else
                        GameActions.ToggleWarMode(World.Player);
                    break;

                case Buttons.Backpack:
                    if (_companionStats == null)
                        GameActions.OpenBackpack(World);
                    else if (World.Mobiles.Get(LocalSerial)?.FindItemByLayer(Layer.Backpack) is { } companionPack)
                        GameActions.DoubleClick(World, companionPack.Serial);
                    break;

                case Buttons.AvatarJournal:
                    SanctuaryJournalGump.Open(World);
                    break;

                case Buttons.Party:
                    OpenPartyManifest();
                    break;

                case Buttons.Profile:
                    GameActions.RequestProfile(LocalSerial);
                    break;

                case Buttons.Buffs:
                    var buffs = UIManager.GetGump<BuffGump>();
                    if (buffs == null)
                        UIManager.Add(new BuffGump(World, 100, 100));
                    else
                        buffs.BringOnTop();
                    break;

                case Buttons.PeaceWarToggle:
                    GameActions.ToggleWarMode(World.Player);

                    break;

                case Buttons.Status:

                    if (LocalSerial == World.Player)
                    {
                        UIManager.GetGump<BaseHealthBarGump>(LocalSerial)?.Dispose();

                        GameActions.OpenStatusBar(World);
                    }
                    else
                    {
                        if (UIManager.GetGump<BaseHealthBarGump>(LocalSerial) != null)
                        {
                            break;
                        }

                        if (World.Mobiles.Get(LocalSerial) is { } mobile && SanctuaryAvatarHealthGump.UsesPortrait(World, mobile))
                        {
                            UIManager.Add(SanctuaryAvatarHealthGump.At(World, mobile,
                                Mouse.Position.X - SanctuaryAvatarHealthGump.FrameWidth / 2, Mouse.Position.Y - 5));
                        }
                        else if (ProfileManager.CurrentProfile.CustomBarsToggled)
                        {
                            Rectangle bounds = new Rectangle(
                                0,
                                0,
                                HealthBarGumpCustom.HPB_WIDTH,
                                HealthBarGumpCustom.HPB_HEIGHT_SINGLELINE
                            );

                            UIManager.Add(
                                new HealthBarGumpCustom(World, LocalSerial)
                                {
                                    X = Mouse.Position.X - (bounds.Width >> 1),
                                    Y = Mouse.Position.Y - 5
                                }
                            );
                        }
                        else
                        {
                            ref readonly var gumpInfo = ref Client.Game.UO.Gumps.GetGump(0x0804);

                            UIManager.Add(
                                new HealthBarGump(World, LocalSerial)
                                {
                                    X = Mouse.Position.X - (gumpInfo.UV.Width >> 1),
                                    Y = Mouse.Position.Y - 5
                                }
                            );
                        }
                    }

                    break;
            }
        }

        private enum Buttons
        {
            Help,
            Options,
            LogOut,
            Journal,
            Quests,
            Skills,
            Guild,
            PeaceWarToggle,
            MovementToggle,
            Status,
            Backpack,
            AvatarJournal,
            Party,
            Profile,
            Buffs
        }

        private class EquipmentSlot : Control
        {
            private ItemGumpFixed _itemGump;
            private readonly PaperDollGump _paperDollGump;

            public EquipmentSlot(
                uint serial,
                int x,
                int y,
                Layer layer,
                PaperDollGump paperDollGump
            )
            {
                X = x;
                Y = y;
                LocalSerial = serial;
                Width = 19;
                Height = 20;
                _paperDollGump = paperDollGump;
                Layer = layer;

                if (paperDollGump._sheet != null)
                {
                    Add(new Line(0, 0, Width, Height, 0xFF456989) { AcceptMouseInput = false });
                    Add(new Line(1, 1, Width - 2, Height - 2, 0xFF212632) { AcceptMouseInput = false });
                }
                else
                {
                    Add(new GumpPicTiled(0, 0, 19, 20, 0x243A) { AcceptMouseInput = false });
                    Add(new GumpPic(0, 0, 0x2344, 0) { AcceptMouseInput = false });
                }

                AcceptMouseInput = true;

                WantUpdateSize = false;
            }

            public Layer Layer { get; }

            public override void Update()
            {
                Item item = _paperDollGump.World.Items.Get(LocalSerial);

                if (item == null || item.IsDestroyed)
                {
                    _itemGump?.Dispose();
                    _itemGump = null;
                    SetTooltip(Layer switch
                    {
                        Layer.Talisman => "Belt lantern slot",
                        Layer.Torso => "Chest armor slot",
                        _ => $"{Layer} slot"
                    });
                }

                Mobile mobile = _paperDollGump.World.Mobiles.Get(_paperDollGump.LocalSerial);

                if (mobile != null)
                {
                    Item it_at_layer = mobile.FindItemByLayer(Layer);

                    if (it_at_layer != null && (_itemGump == null || _itemGump.LocalSerial != it_at_layer.Serial
                        || _itemGump.Graphic != it_at_layer.DisplayedGraphic))
                    {
                        if (_itemGump != null)
                        {
                            _itemGump.Dispose();
                            _itemGump = null;
                        }

                        item = it_at_layer;

                        if (item != null)
                        {
                            LocalSerial = it_at_layer.Serial;

                            Add(
                                _itemGump = new ItemGumpFixed(_paperDollGump, item, 18, 18)
                                {
                                    X = 0,
                                    Y = 0,
                                    Width = 18,
                                    Height = 18,
                                    HighlightOnMouseOver = false,
                                    CanPickUp =
                                        _paperDollGump.World.InGame
                                        && (
                                            _paperDollGump.World.Player.Serial == _paperDollGump.LocalSerial
                                            || _paperDollGump.CanLift
                                        )
                                }
                            );
                        }
                    }
                }

                base.Update();
            }

            private class ItemGumpFixed : ItemGump
            {
                private readonly PaperDollGump _gump;
                private readonly Point _originalSize;
                private readonly Point _point;
                private readonly Rectangle _rect;

                public ItemGumpFixed(PaperDollGump gump, Item item, int w, int h)
                    : base(gump, item.Serial, item.DisplayedGraphic, item.Hue, item.X, item.Y)
                {
                    _gump = gump;
                    Width = w;
                    Height = h;
                    WantUpdateSize = false;

                    _rect = Client.Game.UO.Arts.GetRealArtBounds(item.DisplayedGraphic);

                    _originalSize.X = Width;
                    _originalSize.Y = Height;

                    if (_rect.Width < Width)
                    {
                        _originalSize.X = _rect.Width;
                        _point.X = (Width >> 1) - (_originalSize.X >> 1);
                    }

                    if (_rect.Height < Height)
                    {
                        _originalSize.Y = _rect.Height;
                        _point.Y = (Height >> 1) - (_originalSize.Y >> 1);
                    }
                }

                public override bool AddToRenderLists(RenderLists renderLists, int x, int y, ref float layerDepthRef)
                {
                    Item item = _gump.World.Items.Get(LocalSerial);

                    if (item == null)
                    {
                        Dispose();
                    }

                    if (IsDisposed)
                    {
                        return false;
                    }

                    Vector3 hueVector = ShaderHueTranslator.GetHueVector(
                        MouseIsOver && HighlightOnMouseOver ? 0x0035 : item.Hue,
                        item.ItemData.IsPartialHue,
                        1,
                        true
                    );

                    ref readonly var artInfo = ref Client.Game.UO.Arts.GetArt(item.DisplayedGraphic);

                    var texture = artInfo.Texture;
                    if (texture != null)
                    {
                        float layerDepth = layerDepthRef;
                        var sourceRectangle = artInfo.UV;
                        renderLists.AddGumpWithAtlas
                        (
                            (batcher) =>
                            {
                                batcher.Draw(
                                    texture,
                                    new Rectangle(
                                        x + _point.X,
                                        y + _point.Y,
                                        _originalSize.X,
                                        _originalSize.Y
                                    ),
                                    new Rectangle(
                                        sourceRectangle.X + _rect.X,
                                        sourceRectangle.Y + _rect.Y,
                                        _rect.Width,
                                        _rect.Height
                                    ),
                                    hueVector,
                                    layerDepth
                                );
                                return true;
                            }
                        );

                        return true;
                    }

                    return false;
                }

                public override bool Contains(int x, int y)
                {
                    return true;
                }
            }
        }
    }
}
