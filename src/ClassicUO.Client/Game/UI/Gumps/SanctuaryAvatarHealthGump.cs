// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Xml;
using ClassicUO.Configuration;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.IO;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps;

internal sealed class SanctuaryAvatarHealthGump : BaseHealthBarGump
{
    internal const int FrameWidth = 226;
    internal const int FrameHeight = 101;
    private Label _title;
    private ResourceBar _life, _mana, _stamina;
    private SanctuaryPortrait _portrait;
    private ushort _portraitId;
    private uint _nextVitalsPoll, _lastVitals;
    private bool _hasVitals;

    private bool IsCompanion => LocalSerial != World.Player?.Serial;

    public SanctuaryAvatarHealthGump(World world) : base(world, 0, 0) =>
        AnchorType = ANCHOR_TYPE.SANCTUARY_HEALTHBAR;

    public SanctuaryAvatarHealthGump(World world, Mobile subject) : base(world, subject) =>
        AnchorType = ANCHOR_TYPE.SANCTUARY_HEALTHBAR;

    internal static bool UsesPortrait(World world, Entity entity) =>
        entity is Mobile mobile && (mobile == world.Player || AvatarDialogueClient.IsOwnCompanion(world, mobile));

    internal static bool IsSavedCompanion(XmlElement xml) => xml.GetAttribute("storycompanion") == "true";

    public override void Save(XmlTextWriter writer)
    {
        base.Save(writer);
        if (!IsCompanion)
            return;

        writer.WriteAttributeString("storycompanion", "true");
        if (!ProfileManager.CurrentProfile.SaveHealthbars)
            writer.WriteAttributeString("name", _name ?? "");
    }

    public override void Restore(XmlElement xml)
    {
        if (!IsCompanion)
        {
            base.Restore(xml);
            return;
        }

        _name = xml.GetAttribute("name");
        BuildGump();
    }

    protected override void BuildGump()
    {
        Width = FrameWidth;
        Height = FrameHeight;
        WantUpdateSize = false;
        CanMove = CanCloseWithRightClick = true;
        Add(new SanctuaryBackdrop("character-frame", Width, Height));
        Add(new Line(9, 26, 58, 66, 0xFF547896) { AcceptMouseInput = false });
        Add(new Line(10, 27, 56, 64, 0xFF2E333F) { AcceptMouseInput = false });
        if ((IsCompanion ? World.Mobiles.Get(LocalSerial) : World.Player) is { } subject)
            _portrait = Add(new SanctuaryPortrait(subject, 11, 28, 54, 62));
        _title = Add(new Label(_name ?? "", true, 0x0481, maxwidth: 200, font: 1) { X = 10, Y = 4 });
        _life = Add(new ResourceBar(75, 28, "Life", 0xFF3D49BD));
        _mana = Add(new ResourceBar(75, 50, "Mana", 0xFFA26453));
        _stamina = Add(new ResourceBar(75, 72, "Stamina", 0xFF57A16D));
    }

    public override void Update()
    {
        base.Update();
        if (IsDisposed || _title == null || World.Player is not { } player)
            return;

        if (IsCompanion)
        {
            UpdateCompanion(player);
            return;
        }

        SetTitle(player.Name ?? "");
        _isDead = player.IsDead;
        _life.Set(player.Hits, player.HitsMax);
        _mana.Set(player.Mana, player.ManaMax);
        _stamina.Set(player.Stamina, player.StaminaMax);
    }

    public static SanctuaryAvatarHealthGump At(World world, int x, int y) =>
        At(world, world.Player, x, y);

    public static SanctuaryAvatarHealthGump At(World world, Mobile subject, int x, int y) =>
        new(world, subject) { X = x, Y = y };

    private void SetTitle(string name)
    {
        _name = name;
        if (_title.Text != name)
            _title.Text = name;
    }

    private void UpdateCompanion(PlayerMobile player)
    {
        if (!player.SanctuaryStoryStateReceived)
            return;
        if (player.SanctuaryStoryCompanion != LocalSerial)
        {
            Dispose();
            return;
        }

        if (World.Mobiles.Get(LocalSerial) is { Name: { Length: > 0 } name })
            SetTitle(name);

        uint now = Time.Ticks;
        if (_hasVitals && unchecked(now - _lastVitals) >= StatProtocol.PollMs * 3)
        {
            _hasVitals = false;
            _life.Set(0, -1);
            _mana.Set(0, -1);
            _stamina.Set(0, -1);
        }
        if (World.InGame && unchecked((int)(now - _nextVitalsPoll)) >= 0)
        {
            _nextVitalsPoll = now + StatProtocol.PollMs;
            SanctuaryCharacterStats.RequestCompanion(LocalSerial, CompanionStatRequest.Vitals, CompanionStatProtocol.Version);
        }
    }

    internal static void ReceiveVitals(World world, ref StackDataReader reader)
    {
        if (reader.Remaining != CompanionStatProtocol.VitalsLength - 6)
            return;
        uint serial = reader.ReadUInt32BE();
        if (serial != world.Player.SanctuaryStoryCompanion
            || UIManager.GetGump<SanctuaryAvatarHealthGump>(serial) is not { IsCompanion: true } gump)
            return;

        ushort portrait = reader.ReadUInt16BE();
        if (portrait != 0 && portrait != gump._portraitId)
        {
            gump._portrait?.Dispose();
            gump._portrait = gump.Add(new SanctuaryPortrait(portrait, 11, 28, 54, 62));
            gump._portraitId = portrait;
        }

        int life = reader.ReadInt32BE();
        gump._isDead = life == 0;
        gump._life.Set(life, reader.ReadInt32BE());
        gump._mana.Set(reader.ReadInt32BE(), reader.ReadInt32BE());
        gump._stamina.Set(reader.ReadInt32BE(), reader.ReadInt32BE());
        gump._lastVitals = Time.Ticks;
        gump._hasVitals = true;
    }

    private sealed class ResourceBar : Control
    {
        private const int TrackWidth = 141;
        private readonly Line _fill;
        private readonly Label _value;
        private int _current, _maximum = int.MinValue;

        public ResourceBar(int x, int y, string label, uint color)
        {
            X = x;
            Y = y;
            Width = TrackWidth;
            Height = 17;
            WantUpdateSize = false;
            Add(new Line(0, 0, Width, Height, 0xFF534835) { AcceptMouseInput = false });
            Add(new Line(1, 1, Width - 2, Height - 2, 0xFF1E1920) { AcceptMouseInput = false });
            _fill = Add(new Line(1, 1, 0, Height - 2, color) { AcceptMouseInput = false });
            Add(new Label(label, true, 0x0481, font: 1) { X = 4 });
            _value = Add(new Label("", true, 0x0481, font: 1));
            Set(0, -1);
        }

        public void Set(int current, int max)
        {
            if (current == _current && max == _maximum)
                return;

            _current = current;
            _maximum = max;
            int length = max > 0 ? Math.Clamp(current, 0, max) * (TrackWidth - 2) / max : 0;
            _fill.Width = length;
            _fill.IsVisible = length > 0;
            _value.Text = max < 0 ? "—" : $"{current} / {max}";
            _value.X = Width - 4 - _value.Width;
        }
    }
}
