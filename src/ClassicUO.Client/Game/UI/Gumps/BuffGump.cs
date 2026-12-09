// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using ClassicUO.IO;
using ClassicUO.Network;
using ClassicUO.Renderer;
using ClassicUO.Resources;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Xml;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps
{
    internal class BuffGump : Gump
    {
        private GumpPic _background;
        private Button _button;
        private GumpDirection _direction;
        private ushort _graphic;
        private DataBox _box;
        private int _shiftX, _shiftY;
        private readonly List<BuffControlEntry> _sanctuaryControls = new();
        private BuffIcon[] _sanctuaryEffects = [];
        private uint _target, _selected;
        private long _nextPoll;
        private bool _received;

        public BuffGump(World world) : base(world, 0, 0)
        {
            CanMove = true;
            CanCloseWithRightClick = true;
            AcceptMouseInput = true;
        }

        public BuffGump(World world, int x, int y) : this(world)
        {
            X = x;
            Y = y;

            _direction = GumpDirection.LEFT_HORIZONTAL;
            _graphic = 0x7580;

            SetInScreen();

            BuildGump();
        }

        public override GumpType GumpType => GumpType.Buff;

        private void BuildGump()
        {
            // Undo previous shift to restore anchor position
            X -= _shiftX;
            Y -= _shiftY;
            _shiftX = 0;
            _shiftY = 0;

            WantUpdateSize = true;

            _box?.Clear();
            _box?.Children.Clear();
            _sanctuaryControls.Clear();

            Clear();

            Add(_background = new GumpPic(0, 0, _graphic, 0) { LocalSerial = 1 });

            Add(
                _button = new Button(0, 0x7585, 0x7589, 0x7589)
                {
                    ButtonAction = ButtonAction.Activate
                }
            );

            switch (_direction)
            {
                case GumpDirection.LEFT_HORIZONTAL:
                    _button.X = -2;
                    _button.Y = 36;

                    break;

                case GumpDirection.RIGHT_VERTICAL:
                    _button.X = 34;
                    _button.Y = 78;

                    break;

                case GumpDirection.RIGHT_HORIZONTAL:
                    _button.X = 76;
                    _button.Y = 36;

                    break;

                case GumpDirection.LEFT_VERTICAL:
                default:
                    _button.X = 0;
                    _button.Y = 0;

                    break;
            }

            Add(_box = new DataBox(0, 0, 0, 0) { WantUpdateSize = true });

            if (World.Player != null)
            {
                foreach (var k in World.Player.BuffIcons)
                {
                    _box.Add(new BuffControlEntry(World.Player.BuffIcons[k.Key]));
                }
            }
            foreach (var icon in _sanctuaryEffects)
            {
                if (icon.Timer != 0xFFFF_FFFF && icon.Timer <= Time.Ticks)
                    continue;
                if (icon.OnTarget && World.Mobiles.GetValueOrDefault(_target) is not { IsDead: false })
                    continue;
                var entry = new BuffControlEntry(icon);
                if (!entry.IsDisposed)
                {
                    _box.Add(entry);
                    _sanctuaryControls.Add(entry);
                }
            }
            if (_received && _box.Children.Count == 0)
                _background.SetTooltip(SanctuaryLocalization.Ui("No active effects", "Keine aktiven Effekte", "有効な効果なし"));

            _background.Graphic = _graphic;
            _background.X = 0;
            _background.Y = 0;

            UpdateElements();
        }

        public override void Save(XmlTextWriter writer)
        {
            // Save the anchor position (un-shifted)
            X -= _shiftX;
            Y -= _shiftY;
            base.Save(writer);
            X += _shiftX;
            Y += _shiftY;

            writer.WriteAttributeString("graphic", _graphic.ToString());
            writer.WriteAttributeString("direction", ((int)_direction).ToString());
        }

        public override void Restore(XmlElement xml)
        {
            base.Restore(xml);

            _graphic = ushort.Parse(xml.GetAttribute("graphic"));
            _direction = (GumpDirection)byte.Parse(xml.GetAttribute("direction"));
            BuildGump();
        }
        protected override void UpdateContents()
        {
            BuildGump();
        }

        internal void ShowSanctuaryEffects(uint target, BuffIcon[] effects)
        {
            bool rebuild = !_received || _target != target || _sanctuaryControls.Count != effects.Length;
            _received = true;
            _target = target;
            _sanctuaryEffects = effects;
            if (!rebuild)
            {
                for (int i = 0; i < effects.Length; i++)
                {
                    if (!_sanctuaryControls[i].Refresh(effects[i]))
                    {
                        rebuild = true;
                        break;
                    }
                }
            }
            if (rebuild)
                RequestUpdateContents();
        }

        public override void Update()
        {
            base.Update();
            if (!World.InGame || World.Player is not { SanctuaryNpcInteraction: true })
                return;

            uint selected = World.TargetManager.LastAttack;
            if (World.Mobiles.GetValueOrDefault(selected) is not { IsDead: false })
                selected = World.TargetManager.SelectedTarget;
            if (World.Mobiles.GetValueOrDefault(selected) is not { IsDead: false })
                selected = World.TargetManager.LastTargetInfo.Serial;
            if (_sanctuaryControls.Exists(entry => entry.Icon.OnTarget)
                && World.Mobiles.GetValueOrDefault(_target) is not { IsDead: false })
                RequestUpdateContents();

            if (Time.Ticks < _nextPoll && selected == _selected)
                return;
            _nextPoll = Time.Ticks + 400;
            _selected = selected;
            using var writer = new StackDataWriter(StatusEffectProtocol.RequestLength);
            writer.WriteUInt8(0xBF);
            writer.WriteUInt16BE(StatusEffectProtocol.RequestLength);
            writer.WriteUInt16BE(PortraitProtocol.SubCommand);
            writer.WriteUInt8(PortraitProtocol.Version);
            writer.WriteUInt8(StatusEffectProtocol.Snapshot);
            writer.WriteUInt32BE(selected);
            writer.WriteUInt8(_received ? (byte)0 : (byte)1);
            NetClient.Socket.Send(writer.BufferWritten);
        }

        private void UpdateElements()
        {
            int count = _box.Children.Count;
            var viewport = Client.Game.ClientBounds;
            bool horizontal = _direction is GumpDirection.LEFT_HORIZONTAL or GumpDirection.RIGHT_HORIZONTAL;
            int perLine = _sanctuaryControls.Count == 0 ? int.MaxValue
                : Math.Max(1, ((horizontal ? viewport.Width : viewport.Height) - 110) / 31);

            // Position icons at their natural locations
            for (int i = 0; i < count; i++)
            {
                Control e = _box.Children[i];
                int offset = i % perLine * 31;
                int wrap = i / perLine * 31;

                switch (_direction)
                {
                    case GumpDirection.LEFT_VERTICAL:
                        e.X = 25 + wrap;
                        e.Y = 26 + offset;

                        break;

                    case GumpDirection.LEFT_HORIZONTAL:
                        e.X = 26 + offset;
                        e.Y = 5 + wrap;

                        break;

                    case GumpDirection.RIGHT_VERTICAL:
                        e.X = 5 + wrap;
                        e.Y = _background.Height - 48 - offset;

                        break;

                    case GumpDirection.RIGHT_HORIZONTAL:
                        e.X = _background.Width - 48 - offset;
                        e.Y = 5 + wrap;

                        break;
                }
            }

            // Find if any icons have negative positions (RIGHT variants with many icons)
            int minX = 0, minY = 0;

            for (int i = 0; i < count; i++)
            {
                Control e = _box.Children[i];

                if (e.X < minX)
                    minX = e.X;

                if (e.Y < minY)
                    minY = e.Y;
            }

            // If icons extend beyond origin, shift everything so all coords are non-negative,
            // then move the gump origin to compensate (keeping the background at the same screen position).
            if (minX < 0 || minY < 0)
            {
                int shiftX = minX < 0 ? -minX : 0;
                int shiftY = minY < 0 ? -minY : 0;

                for (int i = 0; i < count; i++)
                {
                    _box.Children[i].X += shiftX;
                    _box.Children[i].Y += shiftY;
                }

                _background.X += shiftX;
                _background.Y += shiftY;
                _button.X += shiftX;
                _button.Y += shiftY;

                _shiftX = -shiftX;
                _shiftY = -shiftY;
                X += _shiftX;
                Y += _shiftY;
            }

            // Explicitly size the box to encompass all icon positions.
            int boxW = 0, boxH = 0;

            for (int i = 0; i < count; i++)
            {
                Control e = _box.Children[i];
                int right = e.X + e.Width;
                int bottom = e.Y + e.Height;

                if (right > boxW)
                    boxW = right;

                if (bottom > boxH)
                    boxH = bottom;
            }

            _box.Width = boxW;
            _box.Height = boxH;
            if (_sanctuaryControls.Count != 0)
            {
                int x = Math.Clamp(X, 0, Math.Max(0, viewport.Width - Math.Max(boxW, _background.X + _background.Width)));
                int y = Math.Clamp(Y, 0, Math.Max(0, viewport.Height - Math.Max(boxH, _background.Y + _background.Height)));
                _shiftX += x - X;
                _shiftY += y - Y;
                X = x;
                Y = y;
            }
        }

        public override void OnButtonClick(int buttonID)
        {
            if (buttonID == 0)
            {
                _graphic++;

                if (_graphic > 0x7582)
                {
                    _graphic = 0x757F;
                }

                switch (_graphic)
                {
                    case 0x7580:
                        _direction = GumpDirection.LEFT_HORIZONTAL;

                        break;

                    case 0x7581:
                        _direction = GumpDirection.RIGHT_VERTICAL;

                        break;

                    case 0x7582:
                        _direction = GumpDirection.RIGHT_HORIZONTAL;

                        break;

                    case 0x757F:
                    default:
                        _direction = GumpDirection.LEFT_VERTICAL;

                        break;
                }

                RequestUpdateContents();
            }
        }

        private enum GumpDirection
        {
            LEFT_VERTICAL,
            LEFT_HORIZONTAL,
            RIGHT_VERTICAL,
            RIGHT_HORIZONTAL
        }

        private class BuffControlEntry : GumpPic
        {
            private byte _alpha;
            private bool _decreaseAlpha;
            private readonly RenderedText _gText;
            private long _updateTooltipTime;
            private string TooltipText => Icon.IsSanctuary ? Icon.Text : $"{Icon.Text}\nID: {Icon.Type}";

            public BuffControlEntry(BuffIcon icon) : base(0, 0, icon.Graphic, 0)
            {
                if (IsDisposed)
                {
                    return;
                }

                Icon = icon;
                _alpha = 0xFF;
                _decreaseAlpha = true;

                _gText = RenderedText.Create(
                    "",
                    0xFFFF,
                    2,
                    true,
                    FontStyle.Fixed | FontStyle.BlackBorder,
                    TEXT_ALIGN_TYPE.TS_CENTER,
                    Width
                );

                AcceptMouseInput = true;
                WantUpdateSize = false;
                CanMove = true;
                if (icon.IsSanctuary)
                {
                    Width = Height = 28;
                    ContainsByBounds = true;
                }

                SetTooltip(TooltipText, icon.IsSanctuary ? 270 : 0);
            }

            public BuffIcon Icon { get; private set; }

            public bool Refresh(BuffIcon icon)
            {
                if (Icon == null || Icon.Graphic != icon.Graphic || Icon.OnTarget != icon.OnTarget || Icon.Harmful != icon.Harmful)
                    return false;
                bool changed = Icon.Text != icon.Text || (Icon.Timer == 0xFFFF_FFFF) != (icon.Timer == 0xFFFF_FFFF);
                Icon = icon;
                if (icon.Timer == 0xFFFF_FFFF || icon.Timer - Time.Ticks >= 10000)
                {
                    _alpha = 0xFF;
                    _decreaseAlpha = true;
                }
                if (changed)
                {
                    _updateTooltipTime = 0;
                    SetTooltip(TooltipText, 270);
                }
                return true;
            }

            public override void Update()
            {
                base.Update();

                if (!IsDisposed && Icon != null)
                {
                    long delta = Icon.Timer == 0xFFFF_FFFF ? 0 : Icon.Timer - Time.Ticks;

                    if (_updateTooltipTime < Time.Ticks && delta > 0)
                    {
                        TimeSpan span = TimeSpan.FromMilliseconds(delta);

                        SetTooltip(
                            string.Format(
                                ResGumps.TimeLeft,
                                TooltipText,
                                span.Hours,
                                span.Minutes,
                                span.Seconds
                            ), Icon.IsSanctuary ? 270 : 0
                        );

                        _updateTooltipTime = Time.Ticks + 1000;

                        if (span.Hours > 0)
                        {
                            _gText.Text = string.Format(ResGumps.Span0Hours, span.Hours);
                        }
                        else
                        {
                            _gText.Text =
                                span.Minutes > 0
                                    ? $"{span.Minutes}:{span.Seconds:00}"
                                    : $"{span.Seconds:00}s";
                        }
                    }

                    if (Icon.Timer != 0xFFFF_FFFF && delta < 10000)
                    {
                        if (delta <= 0)
                        {
                            ((BuffGump)Parent.Parent)?.RequestUpdateContents();
                        }
                        else
                        {
                            int alpha = _alpha;
                            int addVal = (int)((10000 - delta) / 600);

                            if (_decreaseAlpha)
                            {
                                alpha -= addVal;

                                if (alpha <= 60)
                                {
                                    _decreaseAlpha = false;
                                    alpha = 60;
                                }
                            }
                            else
                            {
                                alpha += addVal;

                                if (alpha >= 255)
                                {
                                    _decreaseAlpha = true;
                                    alpha = 255;
                                }
                            }

                            _alpha = (byte)alpha;
                        }
                    }
                }
            }

            public override bool AddToRenderLists(RenderLists renderLists, int x, int y, ref float layerDepthRef)
            {
                float layerDepth = layerDepthRef;
                Vector3 hueVector = ShaderHueTranslator.GetHueVector(0, false, _alpha / 255f, true);

                ref readonly var gumpInfo = ref Client.Game.UO.Gumps.GetGump(Graphic);
                var texture = gumpInfo.Texture;
                if (texture != null)
                {

                    var sourceRectangle = gumpInfo.UV;
                    renderLists.AddGumpWithAtlas
                    (
                        (batcher) =>
                        {
                            if (Icon.IsSanctuary)
                                batcher.Draw(texture, new Rectangle(x, y, Width, Height - 2), sourceRectangle, hueVector, layerDepth);
                            else
                                batcher.Draw(texture, new Vector2(x, y), sourceRectangle, hueVector, layerDepth);
                            return true;
                        }
                    );
                    if (Icon.IsSanctuary)
                    {
                        var color = Icon.Harmful ? new Color(200, 76, 65) : new Color(107, 168, 110);
                        var marker = SolidColorTextureCache.GetTexture(color);
                        renderLists.AddGumpNoAtlas(batcher =>
                        {
                            batcher.Draw(marker, new Rectangle(x, y + Height - 2, Width, 2), null, hueVector, layerDepth);
                            return true;
                        });
                    }
                    if (
                        ProfileManager.CurrentProfile != null
                        && ProfileManager.CurrentProfile.BuffBarTime && Icon.Timer != 0xFFFF_FFFF
                    )
                    {
                        renderLists.AddGumpNoAtlas
                    (
                        (batcher) =>
                        {
                            _gText.Draw(batcher, x - 3, y + Height / 2 - 3, hueVector.Z);
                            return true;
                        }
                    );
                    }
                }

                return true;
            }

            public override void Dispose()
            {
                _gText?.Destroy();
                base.Dispose();
            }
        }
    }
}
