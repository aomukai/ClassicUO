// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Scenes;
using ClassicUO.Input;
using ClassicUO.Renderer;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using Sanctuary;

namespace ClassicUO.Game.GameObjects
{
    internal partial class Mobile
    {
        private const int SIT_OFFSET_Y = 4;
        private static EquipConvData? _equipConvData;
        private static int _characterFrameStartY;
        private static int _startCharacterWaistY;
        private static int _startCharacterKneesY;
        private static int _startCharacterFeetY;
        private static int _characterFrameHeight;

        private ushort _summonFrame;
        private Point _summonOffset;
        private Vector3 _summonTile;
        private ushort _boneBarrierGraphic;
        private ushort _weaponHex;
        private Layer _weaponHexLayer;
        private uint _weaponHexStart;
        private long _weaponHexUntil;

        // Skull displacement from idle in each native skeleton attack frame.
        // The sword-and-shield skeleton shares the bare skeleton's body poses.
        private static readonly Point[,] SkeletonAttackOffsets =
        {
            { new(4, -2), new(4, 6), new(5, 10), new(1, 1) },
            { new(6, 0), new(-6, 6), new(-8, 10), new(0, 1) },
            { new(6, 2), new(-11, 3), new(-15, 5), new(0, 0) },
            { new(1, 3), new(-12, -2), new(-15, 0), new(-2, 0) },
            { new(-4, 2), new(-4, -5), new(-5, -4), new(-1, -1) }
        };

        internal void SetWeaponHex(ushort graphic, Layer layer, int duration)
        {
            if (duration <= 0)
            {
                if (_weaponHex == graphic) { _weaponHex = 0; }
                return;
            }
            if (_weaponHex != graphic) { _weaponHexStart = Time.Ticks; }
            _weaponHex = graphic;
            _weaponHexLayer = layer;
            _weaponHexUntil = (long)Time.Ticks + duration;
        }

        internal void SetBoneBarrierAppearance(ushort graphic)
        {
            if (Client.Game.UO.Arts.GetArt(graphic).Texture != null)
            {
                _boneBarrierGraphic = graphic;
            }
        }

        private const int AvoidanceMilliseconds = 200;
        private uint _avoidanceStart;
        private Vector2 _avoidanceOffset;

        internal void BeginAvoidance(ushort graphic)
        {
            if (IsDead || FindItemByLayer(Layer.Mount) != null)
            {
                return;
            }

            int turn = graphic == SpellEffectGraphics.DodgeFlash ? 4 : 2;
            double angle = ((int)(Direction & Direction.Mask) + turn - 1) * Math.PI / 4;
            _avoidanceOffset = new Vector2((float)(Math.Cos(angle) * 9), (float)(Math.Sin(angle) * 5));
            _avoidanceStart = Time.Ticks;
        }

        private Point GetAvoidanceOffset()
        {
            uint elapsed = Time.Ticks - _avoidanceStart;
            if (elapsed >= AvoidanceMilliseconds || IsDead || Steps.Count > 0)
            {
                return Point.Zero;
            }

            double amount = Math.Sin(Math.PI * elapsed / AvoidanceMilliseconds);
            return new Point((int)Math.Round(_avoidanceOffset.X * amount),
                (int)Math.Round(_avoidanceOffset.Y * amount));
        }

        internal void SetSummonFrame(ushort graphic, int x, int y, Vector3 tile)
        {
            if (SpellEffectGraphics.IsHiddenSummonFrame(graphic) || Client.Game.UO.Arts.GetArt(graphic).Texture != null)
            {
                _summonFrame = graphic;
                _summonOffset = new Point(x, y);
                _summonTile = tile;
            }
        }

        private Point GetSummonOffset()
        {
            if (!SpellEffectGraphics.IsBladeSentinelBody(_summonFrame)) { return _summonOffset; }
            int dx = (int)_summonTile.X - X, dy = (int)_summonTile.Y - Y;
            return _summonOffset + new Point((dx - dy) * 22, (dx + dy) * 22 - ((int)_summonTile.Z - Z) * 4);
        }

        public override bool Draw(UltimaBatcher2D batcher, int posX, int posY, float depth)
        {
            if (IsDestroyed || !AllowedToDraw)
            {
                return false;
            }

            if (_summonFrame != 0)
            {
                if (!SpellEffectGraphics.IsHiddenSummonFrame(_summonFrame))
                {
                    Vector3 hue = ShaderHueTranslator.GetHueVector(0, false, 1f);
                    Point offset = GetSummonOffset();
                    DrawStaticRotated(batcher, _summonFrame, posX + offset.X, posY + offset.Y,
                        0f, hue, depth + offset.Y / 44f);
                }
                return true;
            }

            if (_boneBarrierGraphic != 0)
            {
                ref readonly var art = ref Client.Game.UO.Arts.GetArt(_boneBarrierGraphic);
                FrameInfo = new Rectangle(art.UV.Width / 2, art.UV.Height - 25, art.UV.Width, art.UV.Height);
                Vector3 hue = ShaderHueTranslator.GetHueVector(0, false, AlphaHue / 255f);
                DrawStaticRotated(batcher, _boneBarrierGraphic, posX, posY, 0, hue, depth);
                return true;
            }

            bool charSitting = false;
            ushort overridedHue = 0;

            AnimationsLoader.SittingInfoData seatData = AnimationsLoader.SittingInfoData.Empty;
            _equipConvData = null;
            FrameInfo.X = 0;
            FrameInfo.Y = 0;
            FrameInfo.Width = 0;
            FrameInfo.Height = 0;

            posY -= 3;
            int drawX = posX + (int)Offset.X;
            int drawY = posY + (int)(Offset.Y - Offset.Z);

            drawX += 22;
            drawY += 22;

            if (this == World.Player && !IsDead && ClassStatsClient.Ready)
            {
                Client.Game.GetScene<GameScene>().AddMealLight(drawX, drawY, ClassStatsClient.Get(Sanctuary.StatField.FoodLight));
            }

            // The replacement frames already include their own ground shadow.
            bool hasShadow = !IsDead && !IsHidden && ProfileManager.CurrentProfile.ShadowsEnabled
                && !Client.Game.UO.FileManager.Animations.HasSuccubusAnimationOverride(Graphic);

            if (World.AuraManager.IsEnabled)
            {
                World.AuraManager.Draw(
                    batcher,
                    drawX,
                    drawY,
                    ProfileManager.CurrentProfile.PartyAura && World.Party.Contains(this)
                        ? ProfileManager.CurrentProfile.PartyAuraHue
                        : Notoriety.GetHue(NotorietyFlag),
                    depth
                );
            }

            bool isHuman = IsHuman && DruidFormBody == 0 && !UsesValkyrieBody;

            bool isGargoyle =
                DruidFormBody == 0 && Client.Game.UO.Version >= ClientVersion.CV_7000
                && (Graphic == 666 || Graphic == 667 || Graphic == 0x02B7 || Graphic == 0x02B6);

            Vector3 hueVec = ShaderHueTranslator.GetHueVector(0, false, AlphaHue / 255f * NamedOpacity / 255f);

            if (
                ProfileManager.CurrentProfile.HighlightGameObjects
                && ReferenceEquals(SelectedObject.Object, this)
            )
            {
                overridedHue = Constants.HIGHLIGHT_CURRENT_OBJECT_HUE;
                hueVec.Y = 1;
            }
            else if (SelectedObject.HealthbarObject == this)
            {
                overridedHue = Notoriety.GetHue(NotorietyFlag);
            }
            else if (
                ProfileManager.CurrentProfile.NoColorObjectsOutOfRange
                && Distance > World.ClientViewRange
            )
            {
                overridedHue = Constants.OUT_RANGE_COLOR;
                hueVec.Y = 1;
            }
            else if (World.Player.IsDead && ProfileManager.CurrentProfile.EnableBlackWhiteEffect)
            {
                overridedHue = Constants.DEAD_RANGE_COLOR;
                hueVec.Y = 1;
            }
            else if (IsHidden)
            {
                overridedHue = 0x038E;
            }
            else
            {
                overridedHue = 0;

                if (IsDead)
                {
                    if (!isHuman)
                    {
                        overridedHue = 0x0386;
                    }
                }
                else
                {
                    if (ProfileManager.CurrentProfile.HighlightMobilesByPoisoned)
                    {
                        if (IsPoisoned)
                        {
                            overridedHue = ProfileManager.CurrentProfile.PoisonHue;
                        }
                    }
                    if (ProfileManager.CurrentProfile.HighlightMobilesByParalize)
                    {
                        if (IsParalyzed && NotorietyFlag != NotorietyFlag.Invulnerable)
                        {
                            overridedHue = ProfileManager.CurrentProfile.ParalyzedHue;
                        }
                    }
                    if (ProfileManager.CurrentProfile.HighlightMobilesByInvul)
                    {
                        if (NotorietyFlag != NotorietyFlag.Invulnerable && IsYellowHits)
                        {
                            overridedHue = ProfileManager.CurrentProfile.InvulnerableHue;
                        }
                    }
                }
            }

            bool isAttack = Serial == World.TargetManager.LastAttack;
            bool isUnderMouse =
                World.TargetManager.IsTargeting && ReferenceEquals(SelectedObject.Object, this);

            if (Serial != World.Player.Serial)
            {
                if (isAttack || isUnderMouse)
                {
                    overridedHue = Notoriety.GetHue(NotorietyFlag);
                }
            }

            if (IsDead && (AvatarDialogueClient.IsOwnCompanion(World, this) || AvatarDialogueClient.IsHedgeGhost(World, this)))
            {
                overridedHue = 0x0386;
                hueVec.Z *= 0.45f;
            }

            // Carry the body and all equipment layers together within the native animation frame.
            Point avoidance = GetAvoidanceOffset();
            drawX += avoidance.X;
            drawY += avoidance.Y;

            ProcessSteps(out byte dir);
            byte layerDir = dir;

            Client.Game.UO.Animations.GetAnimDirection(ref dir, ref IsFlipped);

            ushort graphic = GetGraphicForAnimation();
            byte animGroup = GetGroupForAnimation(this, graphic, true);
            byte animIndex = AnimIndex;
            ApplyBossMotion(ref animGroup, ref dir, ref animIndex, ref IsFlipped);

            Item mount = FindItemByLayer(Layer.Mount);
            sbyte mountOffsetY = 0;

            if (isHuman && mount != null && mount.Graphic != 0x3E96)
            {
                ushort mountGraphic = mount.GetGraphicForAnimation();
                byte animGroupMount = 0;

                if (
                    mountGraphic != 0xFFFF
                    && mountGraphic < Client.Game.UO.Animations.MaxAnimationCount
                )
                {
                    if (Mounts.TryGet(mount.Graphic, out var mountInfo))
                    {
                        mountOffsetY = mountInfo.OffsetY;
                    }

                    if (hasShadow)
                    {
                        DrawInternal(
                            batcher,
                            this,
                            null,
                            drawX,
                            drawY + 10,
                            hueVec,
                            IsFlipped,
                            IsFlipped,
                            animIndex,
                            true,
                            graphic,
                            animGroup,
                            dir,
                            isHuman,
                            false,
                            false,
                            false,
                            depth,
                            mountOffsetY,
                            overridedHue,
                            charSitting
                        );

                        animGroupMount = GetGroupForAnimation(this, mountGraphic);

                        DrawInternal(
                            batcher,
                            this,
                            mount,
                            drawX,
                            drawY,
                            hueVec,
                            IsFlipped,
                            IsFlipped,
                            animIndex,
                            true,
                            mountGraphic,
                            animGroupMount,
                            dir,
                            isHuman,
                            false,
                            false,
                            false,
                            depth,
                            mountOffsetY,
                            overridedHue,
                            charSitting
                        );
                    }
                    else
                    {
                        animGroupMount = GetGroupForAnimation(this, mountGraphic);
                    }

                    DrawInternal(
                        batcher,
                        this,
                        mount,
                        drawX,
                        drawY,
                        hueVec,
                        IsFlipped,
                        IsFlipped,
                        animIndex,
                        false,
                        mountGraphic,
                        animGroupMount,
                        dir,
                        isHuman,
                        false,
                        true,
                        false,
                        depth,
                        mountOffsetY,
                        overridedHue,
                        charSitting
                    );

                    drawY += mountOffsetY;
                }
            }
            else
            {
                if (TryGetSittingInfo(out seatData))
                {
                    animGroup = (byte)PeopleAnimationGroup.Stand;
                    animIndex = 0;

                    ProcessSteps(out dir);

                    Client.Game.UO.FileManager.Animations.FixSittingDirection(
                        ref dir,
                        ref IsFlipped,
                        ref drawX,
                        ref drawY,
                        ref seatData
                    );

                    drawY += SIT_OFFSET_Y;

                    if (dir == 3)
                    {
                        if (IsGargoyle)
                        {
                            drawY -= 30 - SIT_OFFSET_Y;
                            animGroup = 42;
                        }
                        else
                        {
                            animGroup = 25;
                        }
                    }
                    else if (IsGargoyle)
                    {
                        animGroup = 42;
                    }
                    else
                    {
                        charSitting = true;
                    }
                }
                else if (hasShadow)
                {
                    DrawInternal(
                        batcher,
                        this,
                        null,
                        drawX,
                        drawY,
                        hueVec,
                        IsFlipped,
                        IsFlipped,
                        animIndex,
                        true,
                        graphic,
                        animGroup,
                        dir,
                        isHuman,
                        false,
                        false,
                        false,
                        depth,
                        mountOffsetY,
                        overridedHue,
                        charSitting
                    );
                }
            }

            // A Warlock pair keeps its weapon in the prominent front hand and its shield-hand book
            // behind the body. Drawing the book before the body (and before the equipment pass)
            // leaves the book half-occluded and lets the weapon paint last, independent of frame.
            Item pairedBook = isHuman ? FindPairedOffHandBook() : null;
            if (pairedBook != null && !IsCovered(this, Layer.TwoHanded))
            {
                ushort bookGraphic = pairedBook.ItemData.AnimID;
                if (bookGraphic != 0)
                {
                    if (isGargoyle)
                    {
                        FixGargoyleEquipments(ref bookGraphic);
                    }

                    if (Client.Game.UO.FileManager.Animations.EquipConversions.TryGetValue(Graphic, out var map)
                        && map.TryGetValue(pairedBook.ItemData.AnimID, out EquipConvData data))
                    {
                        _equipConvData = data;
                        bookGraphic = data.Graphic;
                    }

                    // Animation directions 0 and 2 are the toward-camera diagonals, where the
                    // shield-hand book would otherwise spill out from under the weapon arm.
                    // The body fully covers the book in those facings, so leave it undrawn.
                    if (dir != 0 && dir != 2)
                    {
                        DrawInternal(
                            batcher,
                            this,
                            pairedBook,
                            drawX,
                            drawY,
                            hueVec,
                            !IsFlipped,
                            IsFlipped,
                            animIndex,
                            false,
                            bookGraphic,
                            isGargoyle ? GetGroupForAnimation(this, bookGraphic, true) : animGroup,
                            dir,
                            isHuman,
                            true,
                            false,
                            isGargoyle,
                            depth,
                            0,
                            overridedHue,
                            charSitting
                        );
                    }
                    _equipConvData = null;
                }
            }

            DrawInternal(
                batcher,
                this,
                null,
                drawX,
                drawY,
                hueVec,
                IsFlipped,
                IsFlipped,
                animIndex,
                false,
                graphic,
                animGroup,
                dir,
                isHuman,
                false,
                false,
                isGargoyle,
                depth,
                mountOffsetY,
                overridedHue,
                charSitting
            );

            if (!IsDead && !SummonBodyAppearance.IsBody(graphic) && Graphic is 50 or 56
                && SkeletonCosmetics is not (SkeletonAppearance.None or SkeletonAppearance.SwordAndShield))
            {
                DrawSkeletonCosmetics(batcher, drawX, drawY, graphic, dir, animGroup, animIndex, hueVec.Z, overridedHue, depth);
            }

            if (!IsEmpty)
            {
                // draw order built from the layer algorithm (PaperdollOrder), keyed on
                // the equipped item graphics; cloak is then repositioned by facing
                // direction to match the in-world tables. Stack-allocated, no GC churn.
                Span<Layer> layers = stackalloc Layer[PaperdollOrder.N];
                int layerCount = PaperdollOrder.BuildInWorld(this, IsFemale || isGargoyle, layerDir, layers);

                for (int i = 0; i < layerCount; i++)
                {
                    Layer layer = layers[i];

                    Item item = FindItemByLayer(layer);

                    if (item == null)
                    {
                        continue;
                    }

                    if (layer == Layer.Talisman && BeltLanternGraphics.Matches(item.Graphic))
                    {
                        if (item.Graphic == BeltLanternGraphics.Lit && !IsDead)
                            Client.Game.GetScene<GameScene>().AddSoftLight(drawX, drawY, 132, 0, 1f);
                        continue;
                    }

                    if (IsDead && (layer == Layer.Hair || layer == Layer.Beard))
                    {
                        continue;
                    }

                    if (layer == Layer.TwoHanded && pairedBook != null)
                    {
                        continue;
                    }

                    if (isHuman)
                    {
                        if (IsCovered(this, layer))
                        {
                            continue;
                        }

                        if (item.ItemData.AnimID != 0)
                        {
                            graphic = item.ItemData.AnimID;

                            if (isGargoyle)
                            {
                                FixGargoyleEquipments(ref graphic);
                            }

                            if (
                                Client.Game.UO.FileManager.Animations.EquipConversions.TryGetValue(
                                    Graphic,
                                    out Dictionary<ushort, EquipConvData> map
                                )
                            )
                            {
                                if (map.TryGetValue(item.ItemData.AnimID, out EquipConvData data))
                                {
                                    _equipConvData = data;
                                    graphic = data.Graphic;
                                }
                            }

                            DrawInternal(
                                batcher,
                                this,
                                item,
                                drawX,
                                drawY,
                                hueVec,
                                layer == Layer.TwoHanded && PaperdollBookGraphics.IsBook(item.Graphic)
                                    ? !IsFlipped
                                    : IsFlipped,
                                IsFlipped,
                                animIndex,
                                false,
                                graphic,
                                isGargoyle /*&& item.ItemData.IsWeapon*/
                                && seatData.Graphic == 0
                                    ? GetGroupForAnimation(this, graphic, true)
                                    : animGroup,
                                dir,
                                isHuman,
                                true,
                                false,
                                isGargoyle,
                                depth,
                                mountOffsetY,
                                overridedHue,
                                charSitting
                            );
                        }
                        else
                        {
                            if (item.ItemData.IsLight)
                            {
                                Client.Game
                                    .GetScene<GameScene>()
                                    .AddLight(this, item, drawX, drawY);
                            }
                        }

                        _equipConvData = null;
                    }
                    else
                    {
                        if (item.ItemData.IsLight)
                        {
                            Client.Game.GetScene<GameScene>().AddLight(this, item, drawX, drawY);

                            /*DrawInternal
                            (
                                batcher,
                                this,
                                item,
                                drawX,
                                drawY,
                                IsFlipped,
                                animIndex,
                                false,
                                graphic,
                                animGroup,
                                dir,
                                isHuman,
                                false,
                                alpha: HueVector.Z
                            );
                            */
                            //break;
                        }
                    }
                }
            }

            //if (FileManager.Animations.SittingValue != 0)
            //{
            //    ref var sittingData = ref FileManager.Animations.SittingInfos[FileManager.Animations.SittingValue - 1];

            //    if (FileManager.Animations.Direction == 3 && sittingData.DrawBack &&
            //        HasEquipment && Equipment[(int) Layer.Cloak] == null)
            //    {

            //    }
            //}
            //

            FrameInfo.X = Math.Abs(FrameInfo.X);
            FrameInfo.Y = Math.Abs(FrameInfo.Y);
            FrameInfo.Width = FrameInfo.X + FrameInfo.Width;
            FrameInfo.Height = FrameInfo.Y + FrameInfo.Height;

            return true;
        }

        private static ushort GetAnimationInfo(Mobile owner, Item item, bool isGargoyle)
        {
            if (item.ItemData.AnimID != 0)
            {
                var graphic = item.ItemData.AnimID;

                if (isGargoyle)
                {
                    FixGargoyleEquipments(ref graphic);
                }

                if (
                    Client.Game.UO.FileManager.Animations.EquipConversions.TryGetValue(
                        owner.Graphic,
                        out Dictionary<ushort, EquipConvData> map
                    )
                )
                {
                    if (map.TryGetValue(item.ItemData.AnimID, out EquipConvData data))
                    {
                        _equipConvData = data;
                        graphic = data.Graphic;
                    }
                }

                return graphic;
            }

            return 0xFFFF;
        }

        private static void FixGargoyleEquipments(ref ushort graphic)
        {
            switch (graphic)
            {
                // gargoyle robe
                case 0x01D5:
                    graphic = 0x0156;

                    break;

                // gargoyle dead shroud
                case 0x03CA:
                    graphic = 0x0223;

                    break;

                // gargoyle spellbook
                case 0x03D8:
                    graphic = 329;

                    break;

                // gargoyle necrobook
                case 0x0372:
                    graphic = 330;

                    break;

                // gargoyle chivalry book
                case 0x0374:
                    graphic = 328;

                    break;

                // gargoyle bushido book
                case 0x036F:
                    graphic = 327;

                    break;

                // gargoyle ninjitsu book
                case 0x036E:
                    graphic = 328;

                    break;

                // gargoyle masteries book
                case 0x0426:
                    graphic = 0x042B;

                    break;
                //NOTE: gargoyle mysticism book seems ok. Mha!


                /* into the mobtypes.txt file of 7.0.90+ client version we have:
                 *
                 *   1529 	EQUIPMENT	0		# EQUIP_Shield_Pirate_Male_H
                 *   1530 	EQUIPMENT	0		# EQUIP_Shield_Pirate_Female_H
                 *   1531 	EQUIPMENT	10000	# Equip_Shield_Pirate_Male_G
                 *   1532 	EQUIPMENT	10000	# Equip_Shield_Pirate_Female_G
                 *
                 *   This means that graphic 0xA649 [pirate shield] has 4 tiledata infos.
                 *   Standard client handles it automatically without any issue.
                 *   Maybe it's hardcoded into the client
                 */

                // EQUIP_Shield_Pirate_Male_H
                case 1529:
                    graphic = 1531;

                    break;

                // EQUIP_Shield_Pirate_Female_H
                case 1530:
                    graphic = 1532;

                    break;
            }
        }

        private float SpecialBodyScale => IsDead ? 1f : SkeletonCosmetics switch
        {
            SkeletonAppearance.Executioner => 1.28f,
            SkeletonAppearance.CorruptedHatchling or SkeletonAppearance.Spiderling => SkeletonAppearanceProtocol.SmallBodyScale,
            SkeletonAppearance.FleetCaptain => 2f,
            SkeletonAppearance.BloodIncubus => 1.5f,
            _ => 1f
        };

        private void DrawSkeletonCosmetics(
            UltimaBatcher2D batcher, int x, int y, ushort body, byte direction, byte group, byte index,
            float alpha, ushort highlight, float depth
        )
        {
            var animations = Client.Game.UO.Animations;
            var bodyFrames = animations.GetAnimationFrames(body, group, direction, out _, out _);
            if (bodyFrames.IsEmpty)
            {
                return;
            }

            int bodyFrameCount = bodyFrames.Length;
            // Native monster and equipment sequences have different frame counts.
            var phase = Math.Min(index, bodyFrameCount - 1) / (float)Math.Max(1, bodyFrameCount - 1);
            var motion = (HighAnimationGroup)group;
            bool mage = SkeletonCosmetics is >= SkeletonAppearance.MageHat and <= SkeletonAppearance.MageRobe
                or SkeletonAppearance.BlackRobe or SkeletonAppearance.Jester;
            var pose = motion switch
            {
                HighAnimationGroup.Walk => PeopleAnimationGroup.WalkUnarmed,
                HighAnimationGroup.Attack1 or HighAnimationGroup.Attack2 or HighAnimationGroup.Attack3 or HighAnimationGroup.Cast
                    => mage ? PeopleAnimationGroup.CastDirected : PeopleAnimationGroup.AttackOnehanded,
                HighAnimationGroup.GetHit1 or HighAnimationGroup.GetHit2 or HighAnimationGroup.GetHit3 => PeopleAnimationGroup.GetHit,
                _ => PeopleAnimationGroup.Stand
            };
            var flip = IsFlipped ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            // The skeleton's neck sits farther forward than a human's in the side views.
            int headShift = direction switch { 0 => 4, 1 => 0, 2 => -2, 3 => -6, _ => -4 };
            bool lunging = motion == HighAnimationGroup.Attack1;
            var fittedOffset = lunging ? SkeletonAttackOffsets[direction, Math.Min(index, (byte)3)] : Point.Zero;
            var clothingPose = lunging ? PeopleAnimationGroup.Stand : pose;
            const ushort MageClothHue = 0x04E3;
            const ushort HythlothClothHue = 0x0455;

            void DrawGear(ushort item, PeopleAnimationGroup gearPose, int dx, int dy, float scale, ushort dye, float layer)
            {
                var tiles = Client.Game.UO.FileManager.TileData.StaticData;
                if (item >= tiles.Length || tiles[item].AnimID == 0)
                {
                    return;
                }

                ushort animation = tiles[item].AnimID;
                var frames = animations.GetAnimationFrames(animation, (byte)gearPose, direction, out _, out _, true);
                if (frames.IsEmpty)
                {
                    return;
                }

                ref var sprite = ref frames[(int)Math.Round(phase * (frames.Length - 1))];
                if (sprite.Texture == null)
                {
                    return;
                }

                int anchorX = IsFlipped ? sprite.UV.Width - sprite.Center.X : sprite.Center.X;
                int anchorY = sprite.UV.Height + sprite.Center.Y;
                var position = new Vector2(x + (IsFlipped ? -dx : dx) - anchorX * scale, y + dy - anchorY * scale);
                var ink = ShaderHueTranslator.GetHueVector(highlight == 0 ? dye : highlight, false, alpha);
                batcher.Draw(sprite.Texture, position, sprite.UV, ink, 0f, Vector2.Zero, scale, flip, depth + layer);
            }

            switch (SkeletonCosmetics)
            {
                case SkeletonAppearance.Sword:
                    DrawGear(0x0F5E, pose == PeopleAnimationGroup.WalkUnarmed ? PeopleAnimationGroup.WalkArmed : pose, 0, -1, 1f, 0, 2f);
                    break;
                case SkeletonAppearance.ArmouredWarrior:
                    DrawGear(0x13BF, clothingPose, headShift / 2 + fittedOffset.X * 4 / 5, -5 + fittedOffset.Y, 0.9f, 0, 2f);
                    break;
                case SkeletonAppearance.BlackRobe:
                    DrawGear(0x1F03, clothingPose, headShift / 2 + fittedOffset.X * 3 / 4, -2 + fittedOffset.Y / 2, 1f, HythlothClothHue, 2f);
                    break;
                case SkeletonAppearance.Jester:
                    DrawGear(0x171C, clothingPose, headShift + fittedOffset.X, -6 + fittedOffset.Y, 1f, 0x0481, 4f);
                    break;
                case SkeletonAppearance.Bow:
                case SkeletonAppearance.Crossbow:
                    bool crossbow = SkeletonCosmetics == SkeletonAppearance.Crossbow;
                    var bowPose = lunging
                        ? (crossbow ? PeopleAnimationGroup.AttackCrossbow : PeopleAnimationGroup.AttackBow)
                        : pose == PeopleAnimationGroup.WalkUnarmed ? PeopleAnimationGroup.WalkArmed : pose;
                    DrawGear(crossbow ? (ushort)0x0F50 : (ushort)0x13B2, bowPose, fittedOffset.X, -2 + fittedOffset.Y, 1f, 0, 3f);
                    break;
                case SkeletonAppearance.Mace:
                    DrawGear(0x0F5C, pose == PeopleAnimationGroup.WalkUnarmed ? PeopleAnimationGroup.WalkArmed : pose, 0, -1, 1f, 0, 3f);
                    break;
                case SkeletonAppearance.Executioner:
                    var axePose = lunging ? PeopleAnimationGroup.AttackTwohandedDown
                        : pose == PeopleAnimationGroup.WalkUnarmed ? PeopleAnimationGroup.WalkArmed : pose;
                    DrawGear(0x0F45, axePose, fittedOffset.X, -1 + fittedOffset.Y, 1.28f, 0, 3f);
                    break;
                case SkeletonAppearance.MageHat:
                case SkeletonAppearance.MageStaff:
                case SkeletonAppearance.MageRobe:
                    if (SkeletonCosmetics == SkeletonAppearance.MageRobe)
                    {
                        DrawGear(0x1F03, clothingPose, headShift / 2 + fittedOffset.X * 3 / 4, -2 + fittedOffset.Y / 2, 1f, MageClothHue, 2f);
                    }
                    if (SkeletonCosmetics >= SkeletonAppearance.MageStaff)
                    {
                        var staffPose = pose switch
                        {
                            PeopleAnimationGroup.WalkUnarmed => PeopleAnimationGroup.WalkArmed,
                            PeopleAnimationGroup.CastDirected => PeopleAnimationGroup.AttackTwohandedJab,
                            _ => pose
                        };
                        DrawGear(0x13F8, staffPose, direction == 3 ? 3 : 0, -2, 0.93f, 0, 3f);
                    }
                    DrawGear(0x1718, clothingPose, headShift + fittedOffset.X, -6 + fittedOffset.Y, 1f, MageClothHue, 4f);
                    break;
            }
        }

        private static bool GetTexture(
            ushort graphic,
            byte animGroup,
            ref byte animIndex,
            byte direction,
            out SpriteInfo spriteInfo,
            out bool isUOP
        )
        {
            spriteInfo = default;

            var frames = Client.Game.UO.Animations.GetAnimationFrames(
                graphic,
                animGroup,
                direction,
                out _,
                out isUOP
            );

            if (frames.Length == 0)
            {
                return false;
            }

            if (animIndex < 0)
            {
                animIndex = 0;
            }

            animIndex = (byte)(animIndex % frames.Length);

            spriteInfo = frames[animIndex];

            if (spriteInfo.Texture == null)
            {
                return false;
            }

            return true;
        }

        // A Warlock pairing a weapon with a shield-hand book is drawn as book-behind-body then
        // weapon-on-top. The layer is otherwise the ordinary shield slot, so a lone book or shield
        // stays on the stock path.
        private Item FindPairedOffHandBook()
        {
            Item book = FindItemByLayer(Layer.TwoHanded);
            if (book == null || !PaperdollBookGraphics.IsBook(book.Graphic))
            {
                return null;
            }

            Item weapon = FindItemByLayer(Layer.OneHanded);
            return weapon != null && weapon.ItemData.IsWeapon && weapon.ItemData.AnimID != 0 ? book : null;
        }

        private static void DrawInternal(
            UltimaBatcher2D batcher,
            Mobile owner,
            Item entity,
            int x,
            int y,
            Vector3 hueVec,
            bool mirror,
            bool flip,
            byte frameIndex,
            bool hasShadow,
            ushort id,
            byte animGroup,
            byte dir,
            bool isHuman,
            bool isEquip,
            bool isMount,
            bool forceUOP,
            float depth,
            sbyte mountOffset,
            ushort overridedHue,
            bool charIsSitting
        )
        {
            if (id >= Client.Game.UO.Animations.MaxAnimationCount || owner == null)
            {
                return;
            }

            var frames = Client.Game.UO.Animations.GetAnimationFrames(
                id,
                animGroup,
                dir,
                out var hueFromFile,
                out _,
                isEquip,
                false
            );

            if (hueFromFile == 0)
            {
                hueFromFile = overridedHue;
            }

            if (frames.Length == 0)
            {
                return;
            }

            if (frameIndex >= frames.Length)
            {
                frameIndex = (byte)(frames.Length - 1);
            }
            else if (frameIndex < 0)
            {
                frameIndex = 0;
            }

            ref var spriteInfo = ref frames[frameIndex % frames.Length];

            bool druidForm = entity == null && id == owner.DruidFormBody;
            bool summonBody = entity == null && SummonBodyAppearance.IsBody(id);
            bool scaleEquipment = owner.SkeletonCosmetics is SkeletonAppearance.FleetCaptain or SkeletonAppearance.BloodIncubus;
            float scale = druidForm ? owner.DruidFormScale
                : entity == null || scaleEquipment ? owner.SpecialBodyScale : 1f;
            bool spectral = !owner.IsDead && owner.SkeletonCosmetics is SkeletonAppearance.ShameGhost or SkeletonAppearance.FleetCaptain;
            int anchorX = (int)Math.Round((mirror ? spriteInfo.UV.Width - spriteInfo.Center.X : spriteInfo.Center.X) * scale);
            int anchorY = (int)Math.Round((spriteInfo.UV.Height + spriteInfo.Center.Y) * scale);
            if (spriteInfo.Texture == null)
            {
                if (!(charIsSitting && entity == null && !hasShadow))
                {
                    return;
                }

                goto SKIP;
            }

            x -= anchorX;
            y -= anchorY;

            SKIP:

            if (hasShadow)
            {
                if (spectral)
                    return;
                batcher.DrawShadow(
                    spriteInfo.Texture,
                    new Vector2(x, y),
                    spriteInfo.UV,
                    flip,
                    depth,
                    scale
                );
            }
            else
            {
                ushort hue = overridedHue;
                bool partialHue = false;

                if (hue == 0)
                {
                    hue = druidForm || summonBody ? (ushort)0 : entity?.Hue ?? owner.Hue;
                    partialHue = !isMount && entity != null && entity.ItemData.IsPartialHue;

                    if ((hue & 0x8000) != 0)
                    {
                        partialHue = true;
                        hue &= 0x7FFF;
                    }

                    if (hue == 0)
                    {
                        hue = hueFromFile;

                        if (hue == 0 && _equipConvData.HasValue)
                        {
                            hue = _equipConvData.Value.Color;
                        }

                        partialHue = false;
                    }
                }

                hueVec = ShaderHueTranslator.GetHueVector(hue, partialHue, spectral ? hueVec.Z * 0.62f : hueVec.Z);

                if (spriteInfo.Texture != null)
                {
                    Vector2 pos = new Vector2(x, y);
                    Rectangle rect = spriteInfo.UV;

                    if (charIsSitting)
                    {
                        Vector3 mod = CalculateSitAnimation(y, entity, isHuman, ref spriteInfo);

                        batcher.DrawCharacterSitted(
                            spriteInfo.Texture,
                            pos,
                            rect,
                            mod,
                            hueVec,
                            flip,
                            depth + 1f
                        );
                    }
                    else
                    {
                        int diffY = (spriteInfo.UV.Height + spriteInfo.Center.Y) - mountOffset;

                        int value = Math.Max(1, diffY);
                        int count = Math.Max((spriteInfo.UV.Height / value) + 1, 2);

                        rect.Height = Math.Min(value, rect.Height);
                        int remains = spriteInfo.UV.Height - rect.Height;

                        int tiles = (byte)owner.Direction % 2 == 0 ? 2 : 2;

                        for (int i = 0; i < count; ++i)
                        {
                            batcher.Draw(
                                spriteInfo.Texture,
                                pos,
                                rect,
                                hueVec,
                                0f,
                                Vector2.Zero,
                                scale,
                                flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None,
                                depth + 1f + (i * tiles)
                            );

                            pos.Y += rect.Height * scale;
                            rect.Y += rect.Height;
                            rect.Height = remains;
                            remains -= rect.Height;
                        }
                    }

                    int xx = -anchorX;
                    int yy = -anchorY - 3;
                    int width = (int)Math.Ceiling(spriteInfo.UV.Width * scale);
                    int height = (int)Math.Ceiling(spriteInfo.UV.Height * scale);

                    if (isEquip && entity.Layer == owner._weaponHexLayer && entity.ItemData.IsWeapon
                        && owner._weaponHex != 0 && owner._weaponHexUntil > Time.Ticks && !owner.IsDead && !owner.IsHidden)
                    {
                        int phase = (int)((Time.Ticks - owner._weaponHexStart) / 122 % SpellEffectGraphics.WeaponHexFrames);
                        ref readonly var glow = ref Client.Game.UO.Arts.GetArt((ushort)(owner._weaponHex + phase));
                        if (glow.Texture != null)
                        {
                            // Center the glow on the actual animated equipment sprite.
                            var where = new Vector2(x + (width - glow.UV.Width) / 2f, y + (height - glow.UV.Height) / 2f);
                            var ink = ShaderHueTranslator.GetHueVector(0, false, owner.AlphaHue / 255f);
                            batcher.Draw(glow.Texture, where, glow.UV, ink, 0f, Vector2.Zero, 1,
                                flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, depth + 3.1f);
                        }
                    }

                    if (xx < owner.FrameInfo.X)
                    {
                        owner.FrameInfo.X = xx;
                    }

                    if (yy < owner.FrameInfo.Y)
                    {
                        owner.FrameInfo.Y = yy;
                    }

                    if (owner.FrameInfo.Width < xx + width)
                    {
                        owner.FrameInfo.Width = xx + width;
                    }

                    if (owner.FrameInfo.Height < yy + height)
                    {
                        owner.FrameInfo.Height = yy + height;
                    }
                }

                if (entity != null && entity.ItemData.IsLight)
                {
                    Client.Game
                        .GetScene<GameScene>()
                        .AddLight(owner, entity, mirror ? x + spriteInfo.UV.Width : x, y);
                }
            }
        }

        private static Vector3 CalculateSitAnimation(
            int y,
            Item entity,
            bool isHuman,
            ref SpriteInfo spriteInfo
        )
        {
            Vector3 mod = new Vector3();

            const float UPPER_BODY_RATIO = 0.35f;
            const float MID_BODY_RATIO = 0.60f;
            const float LOWER_BODY_RATIO = 0.94f;

            if (entity == null && isHuman)
            {
                int frameHeight = spriteInfo.UV.Height;
                if (frameHeight == 0)
                {
                    frameHeight = 61;
                }

                _characterFrameStartY =
                    y - (spriteInfo.Texture != null ? 0 : frameHeight - SIT_OFFSET_Y);
                _characterFrameHeight = frameHeight;
                _startCharacterWaistY =
                    (int)(frameHeight * UPPER_BODY_RATIO) + _characterFrameStartY;
                _startCharacterKneesY = (int)(frameHeight * MID_BODY_RATIO) + _characterFrameStartY;
                _startCharacterFeetY =
                    (int)(frameHeight * LOWER_BODY_RATIO) + _characterFrameStartY;

                if (spriteInfo.Texture == null)
                {
                    return mod;
                }
            }

            mod.X = UPPER_BODY_RATIO;
            mod.Y = MID_BODY_RATIO;
            mod.Z = LOWER_BODY_RATIO;

            if (entity != null)
            {
                float itemsEndY = y + spriteInfo.UV.Height;

                if (y >= _startCharacterWaistY)
                {
                    mod.X = 0;
                }
                else if (itemsEndY <= _startCharacterWaistY)
                {
                    mod.X = 1.0f;
                }
                else
                {
                    float upperBodyDiff = _startCharacterWaistY - y;
                    mod.X = upperBodyDiff / spriteInfo.UV.Height;

                    if (mod.X < 0)
                    {
                        mod.X = 0;
                    }
                }

                if (_startCharacterWaistY >= itemsEndY || y >= _startCharacterKneesY)
                {
                    mod.Y = 0;
                }
                else if (_startCharacterWaistY <= y && itemsEndY <= _startCharacterKneesY)
                {
                    mod.Y = 1.0f;
                }
                else
                {
                    float midBodyDiff;

                    if (y >= _startCharacterWaistY)
                    {
                        midBodyDiff = _startCharacterKneesY - y;
                    }
                    else if (itemsEndY <= _startCharacterKneesY)
                    {
                        midBodyDiff = itemsEndY - _startCharacterWaistY;
                    }
                    else
                    {
                        midBodyDiff = _startCharacterKneesY - _startCharacterWaistY;
                    }

                    mod.Y = mod.X + midBodyDiff / spriteInfo.UV.Height;

                    if (mod.Y < 0)
                    {
                        mod.Y = 0;
                    }
                }

                if (itemsEndY <= _startCharacterKneesY)
                {
                    mod.Z = 0;
                }
                else if (y >= _startCharacterKneesY)
                {
                    mod.Z = 1.0f;
                }
                else
                {
                    float lowerBodyDiff = itemsEndY - _startCharacterKneesY;
                    mod.Z = mod.Y + lowerBodyDiff / spriteInfo.UV.Height;

                    if (mod.Z < 0)
                    {
                        mod.Z = 0;
                    }
                }
            }

            return mod;
        }

        public override bool CheckMouseSelection()
        {
            if (ClickThroughSummon && !World.TargetManager.IsTargeting && !Keyboard.Ctrl)
            {
                return false;
            }

            if (IsWardProtectedLazarus || Sanctuary.RavenAppearance.IsFlock(Graphic)) { return false; }
            if (_summonFrame == SpellEffectGraphics.SentryModelGone) { return false; }
            if (SpellEffectGraphics.IsBladeSentinelBody(_summonFrame) || SpellEffectGraphics.IsSentryModelFrame(_summonFrame))
            {
                var arts = Client.Game.UO.Arts;
                ref readonly var art = ref arts.GetArt(_summonFrame);
                Point origin = RealScreenPosition + GetSummonOffset() + new Point(22 - art.UV.Width / 2, 44 - art.UV.Height);
                Point mouse = SelectedObject.TranslatedMousePositionByViewport;
                return arts.PixelCheck(_summonFrame, mouse.X - origin.X, mouse.Y - origin.Y);
            }

            if (_boneBarrierGraphic != 0)
            {
                if (_boneBarrierGraphic == SpellEffectGraphics.BoneBarrierRubble) { return false; }
                var arts = Client.Game.UO.Arts;
                ref readonly var art = ref arts.GetArt(_boneBarrierGraphic);
                Point origin = RealScreenPosition + new Point(22 - art.UV.Width / 2, 44 - art.UV.Height);
                Point mouse = SelectedObject.TranslatedMousePositionByViewport;
                return arts.PixelCheck(_boneBarrierGraphic, mouse.X - origin.X, mouse.Y - origin.Y);
            }

            Point position = RealScreenPosition + GetAvoidanceOffset();
            position.Y -= 3;
            position.X += (int)Offset.X + 22;
            position.Y += (int)(Offset.Y - Offset.Z) + 22;

            Rectangle r = FrameInfo;
            r.X = position.X - r.X;
            r.Y = position.Y - r.Y;

            ClassCombatClient.ConsiderSelectionFallback(this, r);

            if (!r.Contains(SelectedObject.TranslatedMousePositionByViewport))
            {
                return false;
            }

            bool isHuman = IsHuman && DruidFormBody == 0 && !UsesValkyrieBody;
            bool isGargoyle =
                DruidFormBody == 0 && Client.Game.UO.Version >= ClientVersion.CV_7000
                && (Graphic == 666 || Graphic == 667 || Graphic == 0x02B7 || Graphic == 0x02B6);

            var animations = Client.Game.UO.Animations;

            ProcessSteps(out byte dir);
            bool isFlipped = IsFlipped;
            animations.GetAnimDirection(ref dir, ref isFlipped);

            ushort graphic = GetGraphicForAnimation();
            byte animGroup = GetGroupForAnimation(this, graphic, true);
            byte animIndex = AnimIndex;
            ApplyBossMotion(ref animGroup, ref dir, ref animIndex, ref isFlipped);

            byte animGroupBackup = animGroup;
            byte animIndexBackup = animIndex;
            // Inverse mirroring addresses the last source pixel at width - 1.
            int mirrorPixelOffset = ClassCombatClient.Enabled ? 1 : 0;

            SpriteInfo spriteInfo;
            bool isUop;

            if (isHuman)
            {
                Item mount = FindItemByLayer(Layer.Mount);
                if (mount != null)
                {
                    var mountGraphic = mount.GetGraphicForAnimation();

                    if (mountGraphic != 0xFFFF)
                    {
                        var animGroupMount = GetGroupForAnimation(this, mountGraphic);

                        if (
                            GetTexture(
                                mountGraphic,
                                animGroupMount,
                                ref animIndex,
                                dir,
                                out spriteInfo,
                                out isUop
                            )
                        )
                        {
                            int x =
                                position.X
                                - (
                                    isFlipped
                                        ? spriteInfo.UV.Width - spriteInfo.Center.X
                                        : spriteInfo.Center.X
                                );
                            int y = position.Y - (spriteInfo.UV.Height + spriteInfo.Center.Y);

                            if (
                                animations.PixelCheck(
                                    mountGraphic,
                                    animGroupMount,
                                    dir,
                                    isUop,
                                    animIndex,
                                    isFlipped
                                        ? x
                                            + spriteInfo.UV.Width - mirrorPixelOffset
                                            - SelectedObject.TranslatedMousePositionByViewport.X
                                        : SelectedObject.TranslatedMousePositionByViewport.X - x,
                                    SelectedObject.TranslatedMousePositionByViewport.Y - y
                                )
                            )
                            {
                                return true;
                            }

                            if (Mounts.TryGet(mount.Graphic, out var moutInfo))
                            {
                                position.Y += moutInfo.OffsetY;
                            }
                        }
                    }
                }
            }

            if (GetTexture(graphic, animGroup, ref animIndex, dir, out spriteInfo, out isUop))
            {
                float scale = DruidFormScale * SpecialBodyScale;
                int x = position.X - (int)Math.Round((isFlipped ? spriteInfo.UV.Width - spriteInfo.Center.X : spriteInfo.Center.X) * scale);
                int y = position.Y - (int)Math.Round((spriteInfo.UV.Height + spriteInfo.Center.Y) * scale);
                var mouse = SelectedObject.TranslatedMousePositionByViewport;
                int pixelX = (int)Math.Floor((mouse.X - x) / scale);
                int pixelY = (int)Math.Floor((mouse.Y - y) / scale);

                if (
                    animations.PixelCheck(
                        graphic,
                        animGroup,
                        dir,
                        isUop,
                        animIndex,
                        isFlipped ? spriteInfo.UV.Width - mirrorPixelOffset - pixelX : pixelX,
                        pixelY
                    )
                )
                {
                    return true;
                }
            }

            if (!IsEmpty && isHuman)
            {
                for (Layer layer = Layer.Invalid + 1; layer < Layer.Mount; ++layer)
                {
                    Item item = FindItemByLayer(layer);

                    if (
                        item == null
                        || (IsDead && (layer == Layer.Hair || layer == Layer.Beard))
                        || IsCovered(this, layer)
                    )
                    {
                        continue;
                    }

                    graphic = GetAnimationInfo(this, item, isGargoyle);

                    if (graphic != 0xFFFF)
                    {
                        animGroup = animGroupBackup;
                        animIndex = animIndexBackup;

                        if (
                            GetTexture(
                                graphic,
                                animGroup,
                                ref animIndex,
                                dir,
                                out spriteInfo,
                                out isUop
                            )
                        )
                        {
                            int x =
                                position.X
                                - (
                                    isFlipped
                                        ? spriteInfo.UV.Width - spriteInfo.Center.X
                                        : spriteInfo.Center.X
                                );
                            int y = position.Y - (spriteInfo.UV.Height + spriteInfo.Center.Y);

                            if (
                                animations.PixelCheck(
                                    graphic,
                                    animGroup,
                                    dir,
                                    isUop,
                                    animIndex,
                                    isFlipped
                                        ? x
                                            + spriteInfo.UV.Width - mirrorPixelOffset
                                            - SelectedObject.TranslatedMousePositionByViewport.X
                                        : SelectedObject.TranslatedMousePositionByViewport.X - x,
                                    SelectedObject.TranslatedMousePositionByViewport.Y - y
                                )
                            )
                            {
                                return true;
                            }
                        }
                    }
                }
            }

            return false;
        }

        internal static bool IsCovered(Mobile mobile, Layer layer)
        {
            if (mobile.IsEmpty)
            {
                return false;
            }

            // Explicit per-layer occlusion. The paint order alone is not enough: a layer's
            // gump can paint outside the bounds of the item meant to cover it (oversized
            // custom art leaks past the occluder — e.g. chest 0x3DC0 sticking out below
            // robe 0x3CAC), so layers that an occluder is expected to fully hide are culled
            // here. Robe graphics are compared raw (item.Graphic); pants/skirt/robe AnimIDs
            // use the equip AnimID (item.ItemData.AnimID). The exception robe graphics are
            // open/half robes that leave the chest/arms visible.
            Item robe = mobile.FindItemByLayer(Layer.Robe);
            ushort robeGfx = robe?.Graphic ?? 0;
            ushort robeAnim = robe?.ItemData.AnimID ?? 0;

            bool robeLeavesChestVisible =
                robeGfx == 0x9985 || robeGfx == 0x9986 || robeGfx == 0xA2CA
                || robeGfx == 0xA2CB || robeGfx == 0xA412 || robeGfx == 0xB1DE;

            switch (layer)
            {
                case Layer.Shoes:
                {
                    Item pants = mobile.FindItemByLayer(Layer.Pants);
                    ushort pantsAnim = pants?.ItemData.AnimID ?? 0;

                    if (robeAnim != 0x504 && pantsAnim != 0x513 && pantsAnim != 0x514)
                    {
                        ushort pantsGfx = pants?.Graphic ?? 0;

                        if (pantsGfx < 0xAEB2)
                        {
                            if (pantsGfx == 0xAEB1 || pantsGfx == 0x1411)
                            {
                                return true;
                            }

                            if (pantsGfx != 0xAEA2)
                            {
                                // plate/studded legs paint under shoes
                                return mobile.FindItemByLayer(Layer.Legs) != null;
                            }
                        }
                        else
                        {
                            if (pantsGfx == 0xAEC0)
                            {
                                return true;
                            }

                            if (pantsGfx != 0xAECF)
                            {
                                return mobile.FindItemByLayer(Layer.Legs) != null;
                            }
                        }
                    }

                    return true;
                }

                case Layer.Pants:
                {
                    if (mobile.FindItemByLayer(Layer.Legs) != null || robeAnim == 0x504)
                    {
                        return true;
                    }

                    Item pants = mobile.FindItemByLayer(Layer.Pants);
                    ushort pantsAnim = pants?.ItemData.AnimID ?? 0;

                    if (pantsAnim != 0x1EB && pantsAnim != 0x1FA && pantsAnim != 0x200)
                    {
                        return false;
                    }

                    Item skirt = mobile.FindItemByLayer(Layer.Skirt);

                    if (skirt != null)
                    {
                        ushort skirtAnim = skirt.ItemData.AnimID;

                        if (skirtAnim != 0x1C7 && skirtAnim != 0x1E4)
                        {
                            return true;
                        }
                    }

                    if (robe == null)
                    {
                        return false;
                    }

                    if (robeAnim < 0x4EC)
                    {
                        if (robeAnim > 0x4E7)
                        {
                            return false;
                        }

                        return robeAnim != 0x229;
                    }

                    return (uint)(robeAnim - 0x5E2) > 3;
                }

                case Layer.Tunic:
                {
                    // tunic AnimID 0x238 is moved on top of the robe (surcoat); hide it
                    // when a full robe is worn underneath.
                    Item tunic = mobile.FindItemByLayer(Layer.Tunic);

                    if (tunic != null && tunic.ItemData.AnimID == 0x0238)
                    {
                        return robe != null && !robeLeavesChestVisible;
                    }

                    break;
                }

                case Layer.Torso:
                {
                    if (robeGfx != 0 && !robeLeavesChestVisible)
                    {
                        return true;
                    }

                    Item tunic = mobile.FindItemByLayer(Layer.Tunic);

                    if (tunic != null && tunic.Graphic != 0x1541 && tunic.Graphic != 0x1542)
                    {
                        Item torso = mobile.FindItemByLayer(Layer.Torso);

                        if (torso != null && (torso.Graphic == 0x782A || torso.Graphic == 0x782B))
                        {
                            return true;
                        }
                    }

                    break;
                }

                case Layer.Arms:
                    return robeGfx != 0 && !robeLeavesChestVisible;

                case Layer.Necklace:
                {
                    if (robe == null)
                    {
                        return false;
                    }

                    // open/half robes that leave a neck item (AnimID 0x5EC) visible
                    if (robeAnim == 0x5F2 || robeAnim == 0x5F5
                        || (robeAnim >= 0x4E8 && robeAnim <= 0x4EB)
                        || (robeAnim >= 0x5E2 && robeAnim <= 0x5E5))
                    {
                        return false;
                    }

                    Item neck = mobile.FindItemByLayer(Layer.Necklace);

                    return neck != null && neck.ItemData.AnimID == 0x5EC;
                }

                case Layer.Bracelet:
                {
                    Item bracelet = mobile.FindItemByLayer(Layer.Bracelet);

                    return bracelet != null
                        && bracelet.Graphic == 0xB1C0
                        && mobile.FindItemByLayer(Layer.Arms) != null;
                }

                case Layer.Hair:
                {
                    Item helmet = mobile.FindItemByLayer(Layer.Helmet);

                    if (helmet != null && (uint)(helmet.Graphic - 0xA42B) < 2)
                    {
                        return true;
                    }

                    goto case Layer.Helmet;
                }

                case Layer.Helmet:
                    // hair/helmet hidden under a hood-style robe
                    if (robeGfx < 0x4B9E)
                    {
                        if (robeGfx != 0x4B9D)
                        {
                            if (robeGfx < 0x2FBA)
                            {
                                if (robeGfx != 0x2FB9)
                                {
                                    if (robeGfx > 0x2687)
                                    {
                                        return false;
                                    }

                                    if (robeGfx < 0x2683 && (robeGfx < 0x204E || robeGfx > 0x204F))
                                    {
                                        return false;
                                    }
                                }
                            }
                            else if (robeGfx != 0x3173)
                            {
                                return false;
                            }

                            return true;
                        }
                    }
                    else if (robeGfx < 0xA0B0)
                    {
                        if (robeGfx < 0xA0AB && robeGfx != 0x7816)
                        {
                            return false;
                        }
                    }
                    else if (robeGfx != 0xB2B7)
                    {
                        return false;
                    }

                    // these hoods cover the head on every body except gargoyles
                    bool isGargoyle = mobile.Graphic == 0x029A || mobile.Graphic == 0x029B
                        || mobile.Graphic == 0x02B6 || mobile.Graphic == 0x02B7;

                    return !isGargoyle;

                case Layer.Skirt:
                {
                    Item skirt = mobile.FindItemByLayer(Layer.Skirt);
                    ushort skirtAnim = skirt?.ItemData.AnimID ?? 0;

                    if (skirtAnim != 0x1C7 && skirtAnim != 0x1E4)
                    {
                        return false;
                    }

                    Item pants = mobile.FindItemByLayer(Layer.Pants);
                    ushort pantsAnim = pants?.ItemData.AnimID ?? 0;

                    return pantsAnim == 0x1EB || pantsAnim == 0x1FA || pantsAnim == 0x200;
                }
            }

            return false;
        }
    }
}
