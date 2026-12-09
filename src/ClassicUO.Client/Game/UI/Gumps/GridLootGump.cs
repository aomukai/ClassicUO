// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Renderer;
using ClassicUO.Resources;
using Microsoft.Xna.Framework;
using System.Linq;
using System.Collections.Generic;

namespace ClassicUO.Game.UI.Gumps
{
    internal class GridLootGump : Gump
    {
        private const int MAX_WIDTH = 300;
        private const int MAX_HEIGHT = 420;

        private static Point? _lastCorpsePosition;
        private readonly Control _background;
        private readonly Control _buttonPrev,
            _buttonNext,
            _setlootbag;
        private readonly Item _corpse;
        private readonly bool _nearby;
        private readonly bool _themed;

        private readonly Label _currentPageLabel;
        private readonly Label _corpseNameLabel;
        private readonly bool _hideIfEmpty;
        private int _pagesCount;

        public GridLootGump(World world, uint local, bool nearby = false) : base(world, nearby ? 0u : local, 0)
        {
            _nearby = nearby;
            _themed = nearby || ClassCombatClient.Enabled;
            _corpse = World.Items.Get(local);

            if (_corpse == null)
            {
                Dispose();

                return;
            }

            if (World.Player.ManualOpenedCorpses.Contains(LocalSerial))
            {
                World.Player.ManualOpenedCorpses.Remove(LocalSerial);
            }
            else if (
                World.Player.AutoOpenedCorpses.Contains(LocalSerial)
                && ProfileManager.CurrentProfile != null
                && ProfileManager.CurrentProfile.SkipEmptyCorpse
            )
            {
                IsVisible = false;
                _hideIfEmpty = true;
            }

            CanMove = true;
            AcceptMouseInput = true;
            WantUpdateSize = true;
            CanCloseWithRightClick = true;
            _background = Add<Control>(_themed
                ? new SanctuaryBackdrop("character-frame", MAX_WIDTH, 120) { CanCloseWithRightClick = true }
                : new AlphaBlendControl());

            Width = _background.Width;
            Height = _background.Height;

            var profile = ProfileManager.CurrentProfile;
            Point? savedPosition = _nearby ? profile?.NearbyLootPosition : _lastCorpsePosition;
            Location = savedPosition ?? new Point(profile?.GridLootType == 2 ? 200 : 100, 100);
            if (_nearby && savedPosition.HasValue)
            {
                SetInScreen();
            }

            _setlootbag = Add(FooterButton(ResGumps.SetLootBag, 100, 2));
            _setlootbag.IsVisible = !_nearby;
            _buttonPrev = Add(FooterButton(ResGumps.Prev, _themed ? 49 : 40, 0));
            _buttonNext = Add(FooterButton(ResGumps.Next, _themed ? 49 : 40, 1));
            _buttonNext.IsVisible = _buttonPrev.IsVisible = false;

            Add(
                _currentPageLabel = new Label("1", true, _themed ? (ushort)0x0481 : (ushort)999, align: TEXT_ALIGN_TYPE.TS_CENTER)
                {
                    X = Width / 2 - 5,
                    Y = Height - 20
                }
            );

            Add(
                _corpseNameLabel = new Label(
                    GetCorpseName(),
                    true,
                    0x0481,
                    align: TEXT_ALIGN_TYPE.TS_CENTER,
                    maxwidth: 300
                )
                {
                    Width = 300,
                    X = 0,
                    Y = _themed ? 9 : 0
                }
            );
        }

        private Control FooterButton(string caption, int width, int action) =>
            _themed ? new SanctuarySheetButton(0, 0, width, caption, () => OnButtonClick(action))
                : new NiceButton(0, 0, width, 20, ButtonAction.Activate, caption)
                {
                    ButtonParameter = action,
                    IsSelectable = false
                };

        public override void OnButtonClick(int buttonID)
        {
            if (buttonID is 0 or 1)
                ShowPage(ActivePage + (buttonID == 0 ? -1 : 1));
            else if (buttonID == 2)
            {
                GameActions.Print(World, ResGumps.TargetContainerToGrabItemsInto);
                World.TargetManager.SetTargeting(CursorTarget.SetGrabBag, 0, TargetType.Neutral);
            }
            else
            {
                base.OnButtonClick(buttonID);
            }
        }

        private void ShowPage(int page)
        {
            ChangePage(System.Math.Clamp(page, 1, _pagesCount));
            _buttonPrev.IsVisible = ActivePage > 1;
            _buttonNext.IsVisible = ActivePage < _pagesCount;
            _currentPageLabel.IsVisible = !_themed || _pagesCount > 1;
            _currentPageLabel.Text = _themed ? $"{ActivePage} / {_pagesCount}" : ActivePage.ToString();
        }

        protected override void UpdateContents()
        {
            const int GRID_ITEM_SIZE = 50;

            int x = 20;
            int y = 20;

            foreach (GridLootItem gridLootItem in Children.OfType<GridLootItem>())
            {
                gridLootItem.Dispose();
            }

            int count = 0;
            _pagesCount = 1;

            _background.Width = x;
            _background.Height = y;

            int line = 1;
            int row = 0;

            for (int displayGroup = 0; displayGroup < 2; displayGroup++)
            {
                foreach (Item it in LootItems())
                {

                    if (it.IsDestroyed || !ItemBelongsToGroup(it, displayGroup) || !it.IsLootable)
                    {
                        continue;
                    }

                    GridLootItem gridItem = new GridLootItem(this, it, GRID_ITEM_SIZE);

                    if (x >= MAX_WIDTH - 20)
                    {
                        x = 20;
                        ++line;

                        y += gridItem.Height + 20;

                        if (y >= MAX_HEIGHT - 60)
                        {
                            _pagesCount++;
                            y = 20;
                            //line = 1;
                        }
                    }

                    gridItem.X = x;
                    gridItem.Y = y + 20;
                    Add(gridItem, _pagesCount);

                    x += gridItem.Width + 20;
                    ++row;
                    ++count;
                }
            }

            _background.Width = (GRID_ITEM_SIZE + 20) * row + 20;
            _background.Height = 20 + 40 + (GRID_ITEM_SIZE + 20) * line + 40;

            if (_background.Height >= MAX_HEIGHT - 40)
            {
                _background.Height = MAX_HEIGHT;
            }

            _background.Width = MAX_WIDTH;

            ShowPage(ActivePage);

            if (count == 0)
            {
                if (!_nearby)
                {
                    GameActions.Print(World, ResGumps.CorpseIsEmpty);
                    Dispose();
                }
            }
            else if (_hideIfEmpty && !IsVisible)
            {
                IsVisible = true;
            }
        }

        private IEnumerable<Item> LootItems()
        {
            if (_nearby)
            {
                foreach (uint serial in ClassLootClient.Items)
                {
                    if (World.Items.Get(serial) is Item item && !item.IsDestroyed)
                    {
                        yield return item;
                    }
                }
            }
            else
            {
                for (LinkedObject i = _corpse.Items; i != null; i = i.Next)
                {
                    yield return (Item)i;
                }
            }
        }

        private bool ItemBelongsToGroup(Item it, int group)
        {
            // Note: items must be assigned to groups in a mutually-exclusive manner, so that each item occurs only once in the grid
            if (it.ItemData.IsStackable)
                return group > 0;
            else
                return group == 0;
        }

        protected override void OnDragEnd(int x, int y)
        {
            base.OnDragEnd(x, y);

            if (_nearby && ProfileManager.CurrentProfile is { } profile)
            {
                profile.NearbyLootPosition = Location;
            }
        }

        public override void Dispose()
        {
            if (_nearby)
            {
                ClassLootClient.Close();
            }
            if (_corpse != null)
            {
                if (_corpse == SelectedObject.CorpseObject)
                {
                    SelectedObject.CorpseObject = null;
                }
            }

            if (!_nearby && _corpse != null)
            {
                _lastCorpsePosition = Location;
            }

            base.Dispose();
        }

        public override bool AddToRenderLists(RenderLists renderLists, int x, int y, ref float layerDepthRef)
        {
            if (!IsVisible || IsDisposed)
            {
                return false;
            }

            base.AddToRenderLists(renderLists, x, y, ref layerDepthRef);
            if (_themed)
                return true;
            float layerDepth = layerDepthRef;

            Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

            renderLists.AddGumpNoAtlas(
                batcher =>
                {
                    batcher.DrawRectangle(
                        SolidColorTextureCache.GetTexture(Color.Gray),
                        x,
                        y,
                        Width,
                        Height,
                        hueVector,
                        layerDepth
                    );
                    return true;
                }
            );
            return true;
        }

        public override void Update()
        {
            if (_nearby ? !ClassLootClient.Open : _corpse == null || _corpse.IsDestroyed || _corpse.OnGround && _corpse.Distance > 3)
            {
                Dispose();

                return;
            }

            base.Update();

            if (IsDisposed)
            {
                return;
            }

            if (_background.Width < 100)
            {
                _background.Width = 100;
            }

            if (_background.Height < 120)
            {
                _background.Height = 120;
            }

            Width = _background.Width;
            Height = _background.Height;

            _buttonPrev.X = Width - (_themed ? 115 : 80);
            _buttonNext.X = Width - (_themed ? 61 : 40);
            _buttonPrev.Y = _buttonNext.Y = _setlootbag.Y = Height - (_themed ? 36 : 23);
            _setlootbag.X = _themed ? 12 : 3;
            _currentPageLabel.X = (Width - _currentPageLabel.Width) / 2;
            _currentPageLabel.Y = Height - (_themed ? 31 : 20);

            _corpseNameLabel.Text = GetCorpseName();

            WantUpdateSize = true;

            if (
                _corpse != null
                && !_corpse.IsDestroyed
                && UIManager.MouseOverControl != null
                && (
                    UIManager.MouseOverControl == this
                    || UIManager.MouseOverControl.RootParent == this
                )
            )
            {
                SelectedObject.Object = _corpse;
                SelectedObject.CorpseObject = _corpse;
            }
        }

        protected override void OnMouseExit(int x, int y)
        {
            if (_corpse != null && !_corpse.IsDestroyed)
            {
                SelectedObject.CorpseObject = null;
            }
        }

        private string GetCorpseName()
        {
            return _nearby ? $"Nearby loot ({ClassLootClient.Items.Count})" : _corpse.Name?.Length > 0 ? _corpse.Name : "a corpse";
        }

        private class GridLootItem : Control
        {
            private readonly GridLootGump _gump;
            private readonly HitBox _hit;

            public GridLootItem(GridLootGump gump, uint serial, int size)
            {
                _gump = gump;
                LocalSerial = serial;

                Item item = _gump.World.Items.Get(serial);

                if (item == null)
                {
                    Dispose();

                    return;
                }

                CanMove = false;

                HSliderBar amount = new HSliderBar(
                    0,
                    0,
                    size,
                    1,
                    // OSI has an odd behaviour. It uses the Amount field to store unknown data for non stackable items.
                    item.ItemData.IsStackable
                        ? item.Amount
                        : 1,
                    item.ItemData.IsStackable ? item.Amount : 1,
                    HSliderBarStyle.MetalWidgetRecessedBar,
                    true,
                    color: 0xFFFF,
                    drawUp: true
                );

                Add(amount);

                amount.IsVisible = amount.IsEnabled = !_gump._nearby && amount.MaxValue > 1;

                if (gump._themed)
                {
                    Add(new Line(0, 15, size, size, 0xFF486581) { AcceptMouseInput = false });
                    Add(new Line(1, 16, size - 2, size - 2, 0xFF242B3B) { AcceptMouseInput = false });
                }
                else
                {
                    Add(new AlphaBlendControl { Y = 15, Width = size, Height = size });
                }

                _hit = new HitBox(0, 15, size, size, null, 0f);
                Add(_hit);

                if (_gump.World.ClientFeatures.TooltipsEnabled)
                {
                    _hit.SetTooltip(item);
                }

                _hit.MouseUp += (sender, e) =>
                {
                    if (e.Button == MouseButtonType.Left
                        && _gump.World.Items.Get(LocalSerial) is Item { IsDestroyed: false } current)
                    {
                        if (_gump._nearby)
                        {
                            ClassLootClient.Take(current.Serial);
                        }
                        else
                        {
                            GameActions.GrabItem(_gump.World, current, (ushort)amount.Value);
                        }
                    }
                };

                Width = size;
                Height = size + 15;

                WantUpdateSize = false;
            }

            public override bool AddToRenderLists(RenderLists renderLists, int x, int y, ref float layerDepthRef)
            {
                if (IsDisposed)
                {
                    return false;
                }

                // Recall or item pickup can remove the item before the loot list refreshes.
                if (_gump.World.Items.Get(LocalSerial) is not Item { IsDestroyed: false } item)
                {
                    _gump.RequestUpdateContents();
                    return false;
                }

                base.AddToRenderLists(renderLists, x, y, ref layerDepthRef);
                float layerDepth = layerDepthRef;

                Vector3 hueVector = ShaderHueTranslator.GetHueVector(item.Hue, item.ItemData.IsPartialHue, 1f);
                ref readonly var artInfo = ref Client.Game.UO.Arts.GetArt(item.DisplayedGraphic);

                if (artInfo.Texture != null)
                {
                    var rect = Client.Game.UO.Arts.GetRealArtBounds(item.DisplayedGraphic);

                    Point originalSize = new Point(_hit.Width, _hit.Height);
                    Point point = new Point();

                    if (rect.Width < _hit.Width)
                    {
                        originalSize.X = rect.Width;
                        point.X = (_hit.Width >> 1) - (originalSize.X >> 1);
                    }

                    if (rect.Height < _hit.Height)
                    {
                        originalSize.Y = rect.Height;
                        point.Y = (_hit.Height >> 1) - (originalSize.Y >> 1);
                    }
                    var texture = artInfo.Texture;
                    var sourceRectangle = artInfo.UV;
                    renderLists.AddGumpWithAtlas
                    (
                        (batcher) =>
                        {
                            batcher.Draw(
                                texture,
                                new Rectangle(
                                    x + point.X,
                                    y + point.Y + _hit.Y,
                                    originalSize.X,
                                    originalSize.Y
                                ),
                                new Rectangle(
                                    sourceRectangle.X + rect.X,
                                    sourceRectangle.Y + rect.Y,
                                    rect.Width,
                                    rect.Height
                                ),
                                hueVector,
                                layerDepth
                            );
                            return true;
                        }
                    );
                }

                renderLists.AddGumpNoAtlas(
                    batcher =>
                    {
                        batcher.DrawRectangle(
                            SolidColorTextureCache.GetTexture(Color.Gray),
                            x,
                            y + 15,
                            Width,
                            Height - 15,
                            hueVector,
                            layerDepth
                        );
                        return true;
                    }
                );
                if (_hit.MouseIsOver)
                {
                    Vector3 hoverHue = ShaderHueTranslator.GetHueVector(0);
                    hoverHue.Z = 0.2f;
                    renderLists.AddGumpNoAtlas(
                        batcher =>
                        {
                            batcher.Draw(
                                SolidColorTextureCache.GetTexture(Color.Yellow),
                                new Rectangle(x + 1, y + 15, Width - 1, Height - 15),
                                hoverHue,
                                layerDepth
                            );
                            return true;
                        }
                    );
                    hueVector.Z = 1;
                }

                return true;
            }
        }
    }
}
