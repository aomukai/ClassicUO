// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.IO;
using ClassicUO.Assets;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Sanctuary;
using MathHelper = ClassicUO.Utility.MathHelper;

namespace ClassicUO.Game.GameObjects
{
    internal partial class Item
    {
        private static EquipConvData? _equipConvData;

        internal bool IsThroneRoomFloor => Graphic == WorldDecorationGraphics.ThroneRoomFloor && Z == 0
            && (Flags & Flags.Movable) == 0 && WorldDecorationGraphics.InThroneRoom(World.MapIndex, X, Y)
            && World.Player is { } viewer && WorldDecorationGraphics.InThroneRoom(World.MapIndex, viewer.X, viewer.Y);

        internal bool IsMausoleumScenery => OnGround && Z is >= 0 and <= 6 && (Flags & Flags.Movable) == 0
            && (Graphic is 0x051C or 0x027E || Graphic == WorldDecorationGraphics.MausoleumAltarBlocker
                && WorldDecorationGraphics.InAltarFootprint(X - WorldDecorationGraphics.MausoleumX, Y - WorldDecorationGraphics.MausoleumY))
            && WorldDecorationGraphics.InMausoleum(World.MapIndex, X, Y)
            && World.Player is { } viewer && WorldDecorationGraphics.InMausoleum(World.MapIndex, viewer.X, viewer.Y);

        internal bool IsDiabloChamberScenery => (Flags & Flags.Movable) == 0
            && WorldDecorationGraphics.IsDiabloCaveTerrain(World.MapIndex, X, Y, Graphic)
            && World.Player is { } player && WorldDecorationGraphics.InDiabloCave(World.MapIndex, player.X, player.Y)
            && (Z == 0 || (Z == 8 && Graphic is 0x1A07 or 0x1A08));

        public override bool Draw(UltimaBatcher2D batcher, int posX, int posY, float depth)
        {
            if (IsDestroyed)
            {
                return false;
            }

            if (
                ItemData.IsLight
                || DisplayedGraphic >= 0x3E02 && DisplayedGraphic <= 0x3E0B
                || DisplayedGraphic >= 0x3914 && DisplayedGraphic <= 0x3929
            )
            {
                Client.Game.GetScene<GameScene>().AddLight(this, this, posX + 22, posY + 22);
            }

            if (!AllowedToDraw)
            {
                return false;
            }

            if (OnGround && World.MapIndex == 1 && DespiseLighting.IsGlowingMushroom(X, Y, Graphic, Hue))
                Client.Game.GetScene<GameScene>().AddSoftLight(posX + 22, posY + 22, 94, Hue, 0.64f);
            else if (OnGround && Graphic == WorldDecorationGraphics.DiabloLavaBarrier)
            {
                if (X % 4 == Y % 4 && (X & 1) == 0)
                    Client.Game.GetScene<GameScene>().AddSoftLight(posX + 22, posY + 22, 126, 0x0030, 0.75f);
                return false;
            }

            //Engine.DebugInfo.ItemsRendered++;
            Vector3 hueVec;

            posX += (int)Offset.X;
            posY += (int)(Offset.Y + Offset.Z);

            float alpha = AlphaHue / 255f;

            if (IsCorpse)
            {
                hueVec = ShaderHueTranslator.GetHueVector(0, false, alpha);
                return DrawCorpse(batcher, posX, posY - 3, hueVec, depth);
            }

            ushort hue = Hue;
            ushort graphic = DisplayedGraphic;
            if (OnGround && graphic == CampGraphics.Bonfire)
            {
                graphic += (ushort)(Time.Ticks / CampGraphics.BonfireFrameMilliseconds % CampGraphics.BonfireFrames);
                Client.Game.GetScene<GameScene>().AddSoftLight(posX + 22, posY + 19, 132, 0x0033, 0.9f);
            }
            bool partial = ItemData.IsPartialHue;

            if (OnGround)
            {
                if (ItemData.IsAnimated)
                {
                    if (ProfileManager.CurrentProfile.FieldsType == 2)
                    {
                        if (StaticFilters.IsFireField(Graphic))
                        {
                            graphic = Constants.FIELD_REPLACE_GRAPHIC;
                            hue = 0x0020;
                        }
                        else if (StaticFilters.IsParalyzeField(Graphic))
                        {
                            graphic = Constants.FIELD_REPLACE_GRAPHIC;
                            hue = 0x0058;
                        }
                        else if (StaticFilters.IsEnergyField(Graphic))
                        {
                            graphic = Constants.FIELD_REPLACE_GRAPHIC;
                            hue = 0x0070;
                        }
                        else if (StaticFilters.IsPoisonField(Graphic))
                        {
                            graphic = Constants.FIELD_REPLACE_GRAPHIC;
                            hue = 0x0044;
                        }
                        else if (StaticFilters.IsWallOfStone(Graphic))
                        {
                            graphic = Constants.FIELD_REPLACE_GRAPHIC;
                            hue = 0x038A;
                        }
                    }
                }

                if (ItemData.IsContainer && SelectedObject.SelectedContainer == this)
                {
                    hue = 0x0035;
                    partial = false;
                }
            }

            if (
                ProfileManager.CurrentProfile.HighlightGameObjects
                && ReferenceEquals(SelectedObject.Object, this)
            )
            {
                hue = Constants.HIGHLIGHT_CURRENT_OBJECT_HUE;
                partial = false;
            }
            else if (
                ProfileManager.CurrentProfile.NoColorObjectsOutOfRange
                && Distance > World.ClientViewRange
            )
            {
                hue = Constants.OUT_RANGE_COLOR;
            }
            else if (World.Player.IsDead && ProfileManager.CurrentProfile.EnableBlackWhiteEffect)
            {
                hue = Constants.DEAD_RANGE_COLOR;
            }
            else
            {
                if (!IsLocked && !IsMulti && ReferenceEquals(SelectedObject.Object, this))
                {
                    // TODO: check why i put this.
                    //isPartial = ItemData.Weight == 0xFF;
                    hue = 0x0035;
                }
                else if (IsHidden)
                {
                    hue = 0x038E;
                }
            }

            hueVec = ShaderHueTranslator.GetHueVector(hue, partial, alpha);

            if (!IsMulti && !IsCoin && Amount > 1 && ItemData.IsStackable)
            {
                DrawStaticAnimated(batcher, graphic, posX - 5, posY - 5, hueVec, false, depth);
            }

            if (
                !SerialHelper.IsValid(Serial)
                && IsMulti
                && World.TargetManager.TargetingState == CursorTarget.MultiPlacement
            )
            {
                hueVec.Z = 0.5f;
            }

            if (OnGround && WorldDecorationGraphics.IsBucsDryDock(graphic))
            {
                // Draw the scenery at the dock's foreground tile, including its depth against the water.
                posY += 44 * WorldDecorationGraphics.BucsDryDockAnchorShift;
                depth += 2 * WorldDecorationGraphics.BucsDryDockAnchorShift;
            }
            else if (OnGround && WorldDecorationGraphics.IsDragonHoardGround(graphic))
                posY += WorldDecorationGraphics.DragonHoardGroundDrawOffset;
            else if (OnGround && WorldDecorationGraphics.IsDiabloCarpet(graphic))
                posY += WorldDecorationGraphics.DiabloCarpetDrawOffset;
            else if (OnGround && WorldDecorationGraphics.IsDiabloBlood(graphic))
                posY += WorldDecorationGraphics.DiabloRitualDrawOffset;

            DrawStaticAnimated(batcher, graphic, posX, posY, hueVec, false, depth);

            return true;
        }

        // Ground items can remain at their final frame between network updates.
        // Read the flame phase from the render clock for both drawing and picking.
        private byte CorpseFrameIndex => Amount == CampaignBossAppearance.Diablo
            ? (byte)(CampaignBossAppearance.FirstFireFrame + Time.Ticks / 140 % CampaignBossAppearance.CorpseFireFrames)
            : AnimIndex;

        private float CorpseScale => SmallCorpse ? SkeletonAppearanceProtocol.SmallBodyScale : 1f;

        private bool DrawCorpse(
            UltimaBatcher2D batcher,
            int posX,
            int posY,
            Vector3 hueVec,
            float depth
        )
        {
            if (IsDestroyed || World.CorpseManager.Exists(Serial, 0))
            {
                return false;
            }

            if (ProfileManager.CurrentProfile.HideLootedCorpses && ClassLootClient.IsEmpty(Serial))
            {
                return false;
            }

            posX += 22;
            posY += 22;

            byte direction = (byte)((byte)Layer & 0x7F & 7);
            Client.Game.UO.Animations.GetAnimDirection(ref direction, ref IsFlipped);

            byte animIndex = CorpseFrameIndex;
            ushort graphic = GetGraphicForAnimation();

            Client.Game.UO.Animations.ConvertBodyIfNeeded(ref graphic, isCorpse: IsCorpse);
            var animGroup = Client.Game.UO.Animations.GetAnimType(graphic);
            var animFlags = Client.Game.UO.Animations.GetAnimFlags(graphic);
            byte group = Client.Game.UO.FileManager.Animations.GetDeathAction(
                graphic,
                animFlags,
                animGroup,
                UsedLayer
            );

            bool ishuman =
                MathHelper.InRange(Amount, 0x0190, 0x0193)
                || MathHelper.InRange(Amount, 0x00B7, 0x00BA)
                || MathHelper.InRange(Amount, 0x025D, 0x0260)
                || MathHelper.InRange(Amount, 0x029A, 0x029B)
                || MathHelper.InRange(Amount, 0x02B6, 0x02B7)
                || Amount == 0x03DB
                || Amount == 0x03DF
                || Amount == 0x03E2
                || Amount == 0x02E8
                || Amount == 0x02E9;

            DrawLayer(
                batcher,
                posX,
                posY,
                this,
                Layer.Invalid,
                animIndex,
                ishuman,
                Hue,
                IsFlipped,
                hueVec.Z,
                group,
                direction,
                hueVec,
                depth
            );

            // draw order built from the layer algorithm (PaperdollOrder), keyed on
            // equipped item graphics; cloak repositioned by facing direction to match
            // the in-world tables. Stack-allocated, no GC churn.
            Span<Layer> layers = stackalloc Layer[PaperdollOrder.N];
            int layerCount = PaperdollOrder.BuildInWorld(this, altTorsoTable: false, direction, layers);

            for (int i = 0; i < layerCount; i++)
            {
                Layer layer = layers[i];

                DrawLayer(
                    batcher,
                    posX,
                    posY,
                    this,
                    layer,
                    animIndex,
                    ishuman,
                    0,
                    IsFlipped,
                    hueVec.Z,
                    group,
                    direction,
                    hueVec,
                    depth
                );
            }

            return true;
        }

        private void DrawLayer(
            UltimaBatcher2D batcher,
            int posX,
            int posY,
            Item owner,
            Layer layer,
            byte animIndex,
            bool ishuman,
            ushort color,
            bool flipped,
            float alpha,
            byte animGroup,
            byte dir,
            Vector3 hueVec,
            float depth
        )
        {
            _equipConvData = null;
            bool ispartialhue = false;

            ushort graphic;

            if (layer == Layer.Invalid)
            {
                graphic = owner.GetGraphicForAnimation();
            }
            else if (ishuman)
            {
                Item itemEquip = owner.FindItemByLayer(layer);

                if (itemEquip == null)
                {
                    return;
                }

                graphic = itemEquip.ItemData.AnimID;
                ispartialhue = itemEquip.ItemData.IsPartialHue;

                if (
                    Client.Game.UO.FileManager.Animations.EquipConversions.TryGetValue(
                        graphic,
                        out Dictionary<ushort, EquipConvData> map
                    )
                )
                {
                    if (map.TryGetValue(graphic, out EquipConvData data))
                    {
                        _equipConvData = data;
                        graphic = data.Graphic;
                    }
                }

                color = itemEquip.Hue;
            }
            else
            {
                return;
            }

            var frames = Client.Game.UO.Animations.GetAnimationFrames(
                graphic,
                animGroup,
                dir,
                out var newHue,
                out _,
                isEquip: layer != Layer.Invalid,
                isCorpse: layer == Layer.Invalid
            );

            if (color == 0)
            {
                color = newHue;
            }

            if (frames.Length == 0)
            {
                return;
            }

            int fc = frames.Length;

            if (fc > 0 && animIndex >= fc)
            {
                animIndex = (byte)(fc - 1);
            }

            if (animIndex < frames.Length)
            {
                ref var spriteInfo = ref frames[animIndex];

                if (spriteInfo.Texture == null)
                {
                    return;
                }

                float scale = owner.CorpseScale;
                posX -= (int)Math.Round((flipped ? spriteInfo.UV.Width - spriteInfo.Center.X : spriteInfo.Center.X) * scale);
                posY -= (int)Math.Round((spriteInfo.UV.Height + spriteInfo.Center.Y) * scale);

                if (color == 0)
                {
                    if ((color & 0x8000) != 0)
                    {
                        ispartialhue = true;
                        color &= 0x7FFF;
                    }

                    if (color == 0 && _equipConvData.HasValue)
                    {
                        color = _equipConvData.Value.Color;
                        ispartialhue = false;
                    }
                }

                if (
                    ProfileManager.CurrentProfile.NoColorObjectsOutOfRange
                    && owner.Distance > World.ClientViewRange
                )
                {
                    hueVec = ShaderHueTranslator.GetHueVector(
                        Constants.OUT_RANGE_COLOR + 1,
                        false,
                        1
                    );
                }
                else if (
                    World.Player.IsDead && ProfileManager.CurrentProfile.EnableBlackWhiteEffect
                )
                {
                    hueVec = ShaderHueTranslator.GetHueVector(
                        Constants.DEAD_RANGE_COLOR + 1,
                        false,
                        1
                    );
                }
                else
                {
                    if (ClassLootClient.IsEmpty(owner.Serial))
                    {
                        color = 0x0386;
                        ispartialhue = false;
                    }
                    else if (
                        ProfileManager.CurrentProfile.GridLootType > 0
                        && SelectedObject.CorpseObject == owner
                    )
                    {
                        color = 0x0034;
                    }
                    else if (
                        ProfileManager.CurrentProfile.HighlightGameObjects
                        && ReferenceEquals(SelectedObject.Object, owner)
                    )
                    {
                        color = Constants.HIGHLIGHT_CURRENT_OBJECT_HUE;
                    }

                    hueVec = ShaderHueTranslator.GetHueVector(color, ispartialhue, alpha);
                }

                Vector2 pos = new Vector2(posX, posY);
                Rectangle rect = spriteInfo.UV;

                int diffY = (spriteInfo.UV.Height + spriteInfo.Center.Y);
                int value = /*!isMounted && diffX <= 44 ? spriteInfo.UV.Height * 2 :*/
                Math.Max(1, diffY);
                int count = Math.Max((spriteInfo.UV.Height / value) + 1, 2);

                rect.Height = Math.Min(value, rect.Height);
                int remains = spriteInfo.UV.Height - rect.Height;

                int tiles = (byte)owner.Direction % 2 == 0 ? 2 : 2;

                for (int i = 0; i < count; ++i)
                {
                    //hueVec.Y = 1;
                    //hueVec.X = 0x44 + (i * 20);

                    batcher.Draw(
                        spriteInfo.Texture,
                        pos,
                        rect,
                        hueVec,
                        0f,
                        Vector2.Zero,
                        scale,
                        flipped ? SpriteEffects.FlipHorizontally : SpriteEffects.None,
                        depth + 1f + (i * tiles)
                    //depth + (i * tiles) + (owner.PriorityZ * 0.001f)
                    );

                    pos.Y += rect.Height * scale;
                    rect.Y += rect.Height;
                    rect.Height = remains; // Math.Min(value, remains);
                    remains -= rect.Height;
                }
            }
        }

        public override bool CheckMouseSelection()
        {
            if (Graphic is 0x027E or WorldDecorationGraphics.MausoleumAltarBlocker && IsMausoleumScenery) return false;
            if (OnGround && IsDiabloChamberScenery && Graphic != 0x051E
                && !WorldDecorationGraphics.IsDiabloCaveFloor(World.MapIndex, X, Y, Graphic))
                return false;

            if (OnGround && (Graphic == WorldDecorationGraphics.DragonHoard || WorldDecorationGraphics.IsDragonHoardGround(Graphic)
                || WorldDecorationGraphics.IsDiabloFloorArt(Graphic) || Graphic == WorldDecorationGraphics.DiabloLavaBarrier
                || WorldDecorationGraphics.IsBucsDryDock(Graphic)))
                return false;

            if (!IsCorpse)
            {
                if (
                    ReferenceEquals(SelectedObject.Object, this)
                    || World.TargetManager.TargetingState == CursorTarget.MultiPlacement
                )
                {
                    return false;
                }

                ushort graphic = DisplayedGraphic;

                if (OnGround && ItemData.IsAnimated)
                {
                    if (
                        ProfileManager.CurrentProfile.FieldsType == 2
                        && (
                            StaticFilters.IsFireField(Graphic)
                            || StaticFilters.IsParalyzeField(Graphic)
                            || StaticFilters.IsEnergyField(Graphic)
                            || StaticFilters.IsPoisonField(Graphic)
                            || StaticFilters.IsWallOfStone(Graphic)
                        )
                    )
                    {
                        graphic = Constants.FIELD_REPLACE_GRAPHIC;
                    }
                    else
                    {
                        ref UOFileIndex index = ref Client.Game.UO.FileManager.Arts.File.GetValidRefEntry(
                            graphic + 0x4000
                        );

                        graphic += (ushort)index.AnimOffset;
                    }
                }

                if (Client.Game.UO.Arts.GetArt(graphic).Texture != null)
                {
                    ref var index = ref Client.Game.UO.FileManager.Arts.File.GetValidRefEntry(graphic + 0x4000);

                    Point position = RealScreenPosition;
                    position.X += (int)Offset.X;
                    position.Y += (int)(Offset.Y + Offset.Z);
                    position.X -= index.Width;
                    position.Y -= index.Height;

                    if (
                        Client.Game.UO.Arts.PixelCheck(
                            graphic,
                            SelectedObject.TranslatedMousePositionByViewport.X - position.X,
                            SelectedObject.TranslatedMousePositionByViewport.Y - position.Y
                        )
                    )
                    {
                        return true;
                    }
                    else if (!IsMulti && !IsCoin && Amount > 1 && ItemData.IsStackable)
                    {
                        if (
                            Client.Game.UO.Arts.PixelCheck(
                                graphic,
                                SelectedObject.TranslatedMousePositionByViewport.X - position.X + 5,
                                SelectedObject.TranslatedMousePositionByViewport.Y - position.Y + 5
                            )
                        )
                        {
                            return true;
                        }
                    }
                }
            }
            else
            {
                if (!SerialHelper.IsValid(Serial))
                {
                    return false;
                }

                if (ReferenceEquals(SelectedObject.Object, this))
                {
                    return true;
                }

                var animations = Client.Game.UO.Animations;

                Point position = RealScreenPosition;
                position.X += 22;
                position.Y += 22;
                if (SmallCorpse)
                {
                    position.X += (int)Offset.X;
                    position.Y += (int)(Offset.Y + Offset.Z) - 3;
                }
                float scale = CorpseScale;

                byte direction = (byte)((byte)Layer & 0x7F & 7);
                animations.GetAnimDirection(ref direction, ref IsFlipped);
                byte animIndex = CorpseFrameIndex;
                bool ishuman =
                    MathHelper.InRange(Amount, 0x0190, 0x0193)
                    || MathHelper.InRange(Amount, 0x00B7, 0x00BA)
                    || MathHelper.InRange(Amount, 0x025D, 0x0260)
                    || MathHelper.InRange(Amount, 0x029A, 0x029B)
                    || MathHelper.InRange(Amount, 0x02B6, 0x02B7)
                    || Amount == 0x03DB
                    || Amount == 0x03DF
                    || Amount == 0x03E2
                    || Amount == 0x02E8
                    || Amount == 0x02E9;

                Span<Layer> layers = stackalloc Layer[PaperdollOrder.N];
                int layerCount = PaperdollOrder.BuildInWorld(this, altTorsoTable: false, direction, layers);

                for (int i = -1; i < layerCount; i++)
                {
                    // i == -1 draws the base body first, then each equipped layer
                    Layer layer = i == -1 ? Layer.Invalid : layers[i];

                    ushort graphic;

                    if (layer == Layer.Invalid)
                    {
                        graphic = GetGraphicForAnimation();
                    }
                    else if (ishuman)
                    {
                        Item itemEquip = FindItemByLayer(layer);

                        if (itemEquip == null)
                        {
                            continue;
                        }

                        graphic = itemEquip.ItemData.AnimID;

                        if (
                            Client.Game.UO.FileManager.Animations.EquipConversions.TryGetValue(
                                graphic,
                                out Dictionary<ushort, EquipConvData> map
                            )
                        )
                        {
                            if (map.TryGetValue(graphic, out EquipConvData data))
                            {
                                _equipConvData = data;
                                graphic = data.Graphic;
                            }
                        }
                    }
                    else
                    {
                        continue;
                    }

                    animations.ConvertBodyIfNeeded(ref graphic, isCorpse: IsCorpse);
                    var animGroup = animations.GetAnimType(graphic);
                    var animFlags = animations.GetAnimFlags(graphic);
                    byte group = Client.Game.UO.FileManager.Animations.GetDeathAction(
                        graphic,
                        animFlags,
                        animGroup,
                        UsedLayer
                    );
                    var frames = animations.GetAnimationFrames(
                        graphic,
                        group,
                        direction,
                        out _,
                        out var isUOP,
                        false,
                        IsCorpse
                    );

                    if (frames.IsEmpty)
                    {
                        continue;
                    }

                    if (animIndex < 0)
                    {
                        animIndex = 0;
                    }

                    if (animIndex >= 0)
                    {
                        animIndex = (byte)(animIndex % frames.Length);
                    }

                    ref var spriteInfo = ref frames[animIndex];

                    if (spriteInfo.Texture != null)
                    {
                        int x = position.X - (int)Math.Round((IsFlipped ? spriteInfo.UV.Width - spriteInfo.Center.X : spriteInfo.Center.X) * scale);
                        int y = position.Y - (int)Math.Round((spriteInfo.UV.Height + spriteInfo.Center.Y) * scale);
                        ClassCombatClient.ConsiderCorpseFallback(this,
                            new Rectangle(x, y, (int)Math.Ceiling(spriteInfo.UV.Width * scale),
                                (int)Math.Ceiling(spriteInfo.UV.Height * scale)));
                        var mouse = SelectedObject.TranslatedMousePositionByViewport;
                        int pixelX = (int)Math.Floor((mouse.X - x) / scale);
                        int pixelY = (int)Math.Floor((mouse.Y - y) / scale);

                        if (
                            animations.PixelCheck(
                                graphic,
                                group,
                                direction,
                                isUOP,
                                animIndex,
                                IsFlipped ? spriteInfo.UV.Width - (SmallCorpse ? 1 : 0) - pixelX : pixelX,
                                pixelY
                            )
                        )
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }
    }
}
