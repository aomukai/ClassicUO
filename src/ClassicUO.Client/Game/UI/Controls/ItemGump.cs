// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Input;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using System;

namespace ClassicUO.Game.UI.Controls
{
    internal class ItemGump : Control
    {
        private const int StackOffset = 5;
        private ushort _graphic;
        private readonly bool _is_gump;
        private readonly Gump _gump;

        public ItemGump(Gump gump, uint serial, ushort graphic, ushort hue, int x, int y, bool is_gump = false)
        {
            _gump = gump;
            _is_gump = is_gump;

            AcceptMouseInput = true;
            X = (short)x;
            Y = (short)y;
            HighlightOnMouseOver = true;
            CanPickUp = true;
            LocalSerial = serial;
            WantUpdateSize = false;
            CanMove = false;

            Graphic = graphic;
            Hue = hue;

            SetTooltip(serial);
        }

        public ushort Graphic
        {
            get => _graphic;
            set
            {
                _graphic = value;

                ref readonly var spriteInfo = ref _is_gump
                    ? ref Client.Game.UO.Gumps.GetGump(value)
                    : ref Client.Game.UO.Arts.GetArt(value);

                if (spriteInfo.Texture == null)
                {
                    Dispose();

                    return;
                }

                Width = spriteInfo.UV.Width;
                Height = spriteInfo.UV.Height;

                IsPartialHue = !_is_gump && Client.Game.UO.FileManager.TileData.StaticData[value].IsPartialHue;
            }
        }

        public ushort Hue { get; set; }
        public bool IsPartialHue { get; set; }
        public bool HighlightOnMouseOver { get; set; }
        public bool CanPickUp { get; set; }
        public bool UseScale2x { get; set; }

        public override void Update()
        {
            if (IsDisposed)
            {
                return;
            }

            base.Update();

            if (_gump.World.InGame)
            {
                if (
                    CanPickUp
                    && !Client.Game.UO.GameCursor.ItemHold.Enabled
                    && Mouse.LButtonPressed
                    && UIManager.LastControlMouseDown(MouseButtonType.Left) == this
                    && (
                        Mouse.LastLeftButtonClickTime != 0xFFFF_FFFF
                            && Mouse.LastLeftButtonClickTime != 0
                            && Mouse.LastLeftButtonClickTime + Mouse.MOUSE_DELAY_DOUBLE_CLICK
                                < Time.Ticks
                        || CanPickup()
                    )
                )
                {
                    AttemptPickUp();
                }
                else if (MouseIsOver)
                {
                    SelectedObject.Object = _gump.World.Get(LocalSerial);
                }
            }
        }

        public override bool AddToRenderLists(RenderLists renderLists, int x, int y, ref float layerDepthRef)
        {
            if (IsDisposed)
            {
                return false;
            }

            base.AddToRenderLists(renderLists, x, y, ref layerDepthRef);
            float layerDepth = layerDepthRef;

            bool partialHue = IsPartialHue;
            ushort hue = Hue;

            if (HighlightOnMouseOver && MouseIsOver || LocalSerial == SelectedObject.SelectedContainer?.Serial)
            {
                hue = 0x0035;
                partialHue = false;
            }

            Vector3 hueVector = ShaderHueTranslator.GetHueVector(hue, partialHue, 1);

            var spriteInfo = GetDisplaySprite(out _);

            var texture = spriteInfo.Texture;
            if (spriteInfo.Texture != null)
            {
                Rectangle rect = new Rectangle(x, y, Width, Height);


                var sourceRectangle = spriteInfo.UV;
                renderLists.AddGumpWithAtlas
                (
                    batcher =>
                    {

                        batcher.Draw(texture, rect, sourceRectangle, hueVector, layerDepth);

                        Item item = _gump.World.Items.Get(LocalSerial);

                        if (
                            item != null
                            && !item.IsMulti
                            && !item.IsCoin
                            && item.Amount > 1
                            && item.ItemData.IsStackable
                        )
                        {
                            rect.X += StackOffset;
                            rect.Y += StackOffset;

                            batcher.Draw(texture, rect, sourceRectangle, hueVector, layerDepth);
                        }

                        return true;
                    }
                );
            }

            return true;
        }

        public override bool Contains(int x, int y)
        {
            if (GetDisplaySprite(out bool scale2x).Texture == null)
            {
                return false;
            }

            x -= Offset.X;
            y -= Offset.Y;

            if (
                !scale2x
                && ProfileManager.CurrentProfile != null
                && ProfileManager.CurrentProfile.ScaleItemsInsideContainers
            )
            {
                float scale = UIManager.ContainerScale;

                x = (int)(x / scale);
                y = (int)(y / scale);
            }

            if (PixelCheck(x, y))
            {
                return true;
            }

            Item item = _gump.World.Items.Get(LocalSerial);
            return item != null && !item.IsCoin && (!scale2x || !item.IsMulti)
                && item.Amount > 1 && item.ItemData.IsStackable
                && PixelCheck(x - StackOffset, y - StackOffset);

            bool PixelCheck(int px, int py)
            {
                if (scale2x)
                {
                    return Client.Game.UO.Arts.Scale2xPixelCheck(Graphic, px, py);
                }

                return _is_gump
                    ? Client.Game.UO.Gumps.PixelCheck(Graphic, px, py)
                    : Client.Game.UO.Arts.PixelCheck(Graphic, px, py);
            }
        }

        private SpriteInfo GetDisplaySprite(out bool scale2x)
        {
            if (UseScale2x)
            {
                var sprite = Client.Game.UO.Arts.GetScale2xArt(Graphic);
                if (sprite.Texture != null && sprite.UV.Width == Width && sprite.UV.Height == Height)
                {
                    scale2x = true;
                    return sprite;
                }
            }

            scale2x = false;
            return _is_gump ? Client.Game.UO.Gumps.GetGump(Graphic) : Client.Game.UO.Arts.GetArt(Graphic);
        }

        protected override void CloseWithRightClick()
        {
            if (ClassBeltClient.UseInventoryScroll(_gump.World, LocalSerial)) { return; }
            base.CloseWithRightClick();
        }

        protected override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            SelectedObject.Object = _gump.World.Get(LocalSerial);
            base.OnMouseUp(x, y, button);
        }

        protected override void OnMouseOver(int x, int y)
        {
            SelectedObject.Object = _gump.World.Get(LocalSerial);
        }

        private bool CanPickup()
        {
            Point offset = Mouse.LDragOffset;

            if (
                Math.Abs(offset.X) < Constants.MIN_PICKUP_DRAG_DISTANCE_PIXELS
                && Math.Abs(offset.Y) < Constants.MIN_PICKUP_DRAG_DISTANCE_PIXELS
            )
            {
                return false;
            }

            SplitMenuGump split = UIManager.GetGump<SplitMenuGump>(LocalSerial);

            if (split == null)
            {
                return true;
            }

            split.X = Mouse.LClickPosition.X - 80;
            split.Y = Mouse.LClickPosition.Y - 40;
            UIManager.AttemptDragControl(split, true);
            split.BringOnTop();

            return false;
        }

        protected override bool OnMouseDoubleClick(int x, int y, MouseButtonType button)
        {
            if (button != MouseButtonType.Left || _gump.World.TargetManager.IsTargeting)
            {
                return false;
            }

            Item item = _gump.World.Items.Get(LocalSerial);
            Item container;

            if (
                !Keyboard.Ctrl
                && ProfileManager.CurrentProfile.DoubleClickToLootInsideContainers
                && item != null
                && !item.IsDestroyed
                && !item.ItemData.IsContainer
                && item.IsEmpty
                && (container = _gump.World.Items.Get(item.RootContainer)) != null
                && container != _gump.World.Player.FindItemByLayer(Layer.Backpack)
            )
            {
                GameActions.GrabItem(_gump.World, LocalSerial, item.Amount);
            }
            else
            {
                GameActions.DoubleClick(_gump.World, LocalSerial);
            }

            return true;
        }

        private void AttemptPickUp()
        {
            if (CanPickUp)
            {
                ref readonly var spriteInfo = ref _is_gump
                    ? ref Client.Game.UO.Gumps.GetGump(Graphic)
                    : ref Client.Game.UO.Arts.GetArt(Graphic);

                int centerX = spriteInfo.UV.Width >> 1;
                int centerY = spriteInfo.UV.Height >> 1;

                if (
                    ProfileManager.CurrentProfile != null
                    && ProfileManager.CurrentProfile.ScaleItemsInsideContainers
                )
                {
                    float scale = UIManager.ContainerScale;
                    centerX = (int)(centerX * scale);
                    centerY = (int)(centerY * scale);
                }

                if (
                    ProfileManager.CurrentProfile != null
                    && ProfileManager.CurrentProfile.RelativeDragAndDropItems
                )
                {
                    Point p = new Point(
                        centerX - (Mouse.Position.X - ScreenCoordinateX),
                        centerY - (Mouse.Position.Y - ScreenCoordinateY)
                    );

                    GameActions.PickUp(_gump.World, LocalSerial, centerX, centerY, offset: p, is_gump: _is_gump);
                }
                else
                {
                    GameActions.PickUp(_gump.World, LocalSerial, centerX, centerY, is_gump: _is_gump);
                }
            }
        }
    }
}
