using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Scenes;
using ClassicUO.Assets;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Sanctuary;

namespace ClassicUO.Game.GameObjects
{
    partial class GameEffect
    {
        private static readonly Lazy<BlendState> _multiplyBlendState = new Lazy<BlendState>
        (
            () =>
            {
                BlendState state = new BlendState
                {
                    ColorSourceBlend = Microsoft.Xna.Framework.Graphics.Blend.Zero,
                    ColorDestinationBlend = Microsoft.Xna.Framework.Graphics.Blend.SourceColor
                };

                return state;
            }
        );

        private static readonly Lazy<BlendState> _screenBlendState = new Lazy<BlendState>
        (
            () =>
            {
                BlendState state = new BlendState
                {
                    ColorSourceBlend = Microsoft.Xna.Framework.Graphics.Blend.One,
                    ColorDestinationBlend = Microsoft.Xna.Framework.Graphics.Blend.One
                };

                return state;
            }
        );

        private static readonly Lazy<BlendState> _screenLessBlendState = new Lazy<BlendState>
        (
            () =>
            {
                BlendState state = new BlendState
                {
                    ColorSourceBlend = Microsoft.Xna.Framework.Graphics.Blend.DestinationColor,
                    ColorDestinationBlend = Microsoft.Xna.Framework.Graphics.Blend.InverseSourceAlpha
                };

                return state;
            }
        );

        private static readonly Lazy<BlendState> _normalHalfBlendState = new Lazy<BlendState>
        (
            () =>
            {
                BlendState state = new BlendState
                {
                    ColorSourceBlend = Microsoft.Xna.Framework.Graphics.Blend.DestinationColor,
                    ColorDestinationBlend = Microsoft.Xna.Framework.Graphics.Blend.SourceColor
                };

                return state;
            }
        );

        private static readonly Lazy<BlendState> _shadowBlueBlendState = new Lazy<BlendState>
        (
            () =>
            {
                BlendState state = new BlendState
                {
                    ColorSourceBlend = Microsoft.Xna.Framework.Graphics.Blend.SourceColor,
                    ColorDestinationBlend = Microsoft.Xna.Framework.Graphics.Blend.InverseSourceColor,
                    ColorBlendFunction = BlendFunction.ReverseSubtract
                };

                return state;
            }
        );


        public override bool Draw(UltimaBatcher2D batcher, int posX, int posY, float depth)
        {
            if (IsDestroyed || !AllowedToDraw)
            {
                return false;
            }

            if (AnimationGraphic == 0xFFFF)
            {
                return false;
            }

            ref StaticTiles data = ref Client.Game.UO.FileManager.TileData.StaticData[Graphic];

            posX += (int)Offset.X;
            posY += (int)(Offset.Z + Offset.Y);

            if (Source is Mobile marked &&
                (SpellEffectGraphics.IsCurseMark(Graphic) || SpellEffectGraphics.IsSigilMark(Graphic)
                    || SpellEffectGraphics.IsWeaponHexMark(Graphic)
                    || Graphic is SpellEffectGraphics.RancorSigilConfusion or SpellEffectGraphics.CurseFade or SpellEffectGraphics.RavenBlind
                    or SpellEffectGraphics.ConvictionContact
                    or SpellEffectGraphics.ConversionMark or SpellEffectGraphics.ConversionLock or SpellEffectGraphics.ConversionFade
                    or SpellEffectGraphics.DefilerLinkMark or SpellEffectGraphics.DeathMarkGlyph))
            {
                if (marked.IsDead || marked.IsHidden &&
                    (SpellEffectGraphics.IsSigilMark(Graphic) || SpellEffectGraphics.IsWeaponHexMark(Graphic)
                        || Graphic == SpellEffectGraphics.RancorSigilConfusion))
                { return false; }
                // Place the mark in the upper body on targets of different heights.
                posY -= Math.Clamp((marked.FrameInfo.Y - 45) / 2, 0, 34);
            }

            if (Graphic is SpellEffectGraphics.PoisonAfflicted or SpellEffectGraphics.PoisonClear
                or SpellEffectGraphics.WoundActive or SpellEffectGraphics.WoundFade && Source is Mobile afflicted)
            {
                if (afflicted.IsDead) { return false; }
                posY -= Math.Clamp((afflicted.FrameInfo.Y - 46) / 2, 0, 30);
            }

            bool barbarianTorsoEffect = SpellEffectGraphics.IsBarbarianStrikeAttached(Graphic)
                || SpellEffectGraphics.IsBarbarianPairedAttached(Graphic)
                || Graphic is SpellEffectGraphics.LeapAttackSwing or SpellEffectGraphics.WhirlwindSpin;
            bool martialSwing = SpellEffectGraphics.IsMartialSwing(Graphic) || SpellEffectGraphics.IsDragonSweep(Graphic);
            bool bladeAttached = SpellEffectGraphics.IsAssassinBladeAttached(Graphic);
            bool shadowTorso = SpellEffectGraphics.IsAssassinShadowTorso(Graphic) || SpellEffectGraphics.IsShadowSummonCast(Graphic);
            bool shadowVeil = SpellEffectGraphics.IsShadowSummonVeil(Graphic);
            bool demonCast = SpellEffectGraphics.IsWarlockDemonCast(Graphic);
            bool ritualTorso = SpellEffectGraphics.IsWarlockRitualTorso(Graphic);
            bool trapThrow = Graphic is SpellEffectGraphics.FireBlastThrow or SpellEffectGraphics.ShockWebThrow;
            if ((bladeAttached || trapThrow || shadowVeil || SpellEffectGraphics.IsShadowSummonCast(Graphic)
                    || demonCast || SpellEffectGraphics.IsWarlockDemonLoop(Graphic)
                    || SpellEffectGraphics.IsWarlockRitualAnimation(Graphic)
                    || SpellEffectGraphics.IsAssassinShadowAnimation(Graphic))
                && Source is Mobile effectOwner && (effectOwner.IsDead || effectOwner.IsHidden))
            {
                return false;
            }

            if (Source is Mobile { IsGargoyle: true, IsFlying: true }
                && (Sanctuary.SpellEffectGraphics.IsWardAnimation(Graphic)
                    || Sanctuary.SpellEffectGraphics.IsEnchantAnimation(Graphic)
                    || Sanctuary.SpellEffectGraphics.IsAmazonAvoidance(Graphic)
                    || SpellEffectGraphics.IsBarbarianCryAnimation(Graphic)
                    || barbarianTorsoEffect
                    || martialSwing
                    || bladeAttached
                    || shadowTorso
                    || demonCast
                    || ritualTorso
                    || trapThrow
                    || Graphic is SpellEffectGraphics.FindPotionCast or SpellEffectGraphics.FindItemCast
                    || Graphic is SpellEffectGraphics.BoneArmorWard or SpellEffectGraphics.BoneArmorBreak
                        or SpellEffectGraphics.BoneArmorCatch
                        or SpellEffectGraphics.PoisonAfflicted or SpellEffectGraphics.PoisonClear or SpellEffectGraphics.BloodGolemHeal
                        or SpellEffectGraphics.WoundActive or SpellEffectGraphics.WoundFade
                        or SpellEffectGraphics.DruidHungerMana or SpellEffectGraphics.HolyBoltRelease
                        or SpellEffectGraphics.HolyBoltHeal or SpellEffectGraphics.BlessedHammerRelease
                        or SpellEffectGraphics.PrayerHeal or SpellEffectGraphics.CleansingPurify or SpellEffectGraphics.MeditationMana
                        or SpellEffectGraphics.RedemptionLife or SpellEffectGraphics.RedemptionMana
                        or SpellEffectGraphics.ConcentrationGuard
                        or SpellEffectGraphics.HolyShieldRaise or SpellEffectGraphics.HolyShieldShell
                        or SpellEffectGraphics.HolyShieldBlock or SpellEffectGraphics.HolyShieldFade
                        or SpellEffectGraphics.ConvictionContact
                        or SpellEffectGraphics.SacrificeSwing or SpellEffectGraphics.SmiteSwing or SpellEffectGraphics.VengeanceSwing
                        or SpellEffectGraphics.ZealSwing or SpellEffectGraphics.ChargeLaunch or SpellEffectGraphics.ConversionSwing
                        or SpellEffectGraphics.ConversionMark or SpellEffectGraphics.ConversionLock or SpellEffectGraphics.ConversionFade
                    || Graphic is Sanctuary.SpellEffectGraphics.NovaCast or Sanctuary.SpellEffectGraphics.NovaContact
                        or Sanctuary.SpellEffectGraphics.TelekinesisCast or Sanctuary.SpellEffectGraphics.TelekinesisContact))
            {
                // These close-in melee effects are centered on the airborne torso.
                posY -= barbarianTorsoEffect || martialSwing || bladeAttached || shadowTorso || trapThrow || demonCast || ritualTorso ? 12 : 44;
            }

            if (Graphic == SpellEffectGraphics.DruidHungerMana)
            {
                // Keep the mana ribbon visible alongside Hunger's shared life flare.
                posX += 23;
            }

            if (Graphic is SpellEffectGraphics.HexSiphonLife or SpellEffectGraphics.HexSiphonMana)
            {
                posX += Graphic == SpellEffectGraphics.HexSiphonLife ? -12 : 12;
                if (Source is Mobile { IsGargoyle: true, IsFlying: true }) { posY -= 20; }
            }

            if (Source is Mobile psychic && SpellEffectGraphics.IsWarlockPsychicAnimation(Graphic))
            {
                if (psychic.IsDead || psychic.IsHidden) { return false; }
                if (psychic is { IsGargoyle: true, IsFlying: true }) { posY -= 20; }
            }

            if (Graphic == SpellEffectGraphics.RedemptionLife) { posX -= 19; }
            if (Graphic == SpellEffectGraphics.RedemptionMana) { posX += 19; }

            if (Graphic == SpellEffectGraphics.CombatStun && Source is Mobile stunned)
            {
                if (stunned.IsDead) { return false; }
                posY -= Math.Clamp(stunned.FrameInfo.Y - 45, 0, 45);
            }

            if ((SpellEffectGraphics.IsPaladinAuraLoop(Graphic) || SpellEffectGraphics.IsBarbarianCryWard(Graphic)
                || SpellEffectGraphics.IsBarbarianStrikeStatus(Graphic)
                || Graphic is SpellEffectGraphics.WhirlwindSpin or SpellEffectGraphics.FrenzySpeed)
                && Source is Mobile { IsDead: true })
            {
                return false;
            }

            if (Graphic == SpellEffectGraphics.HeavenFistWarning && Source is Mobile { IsDead: true })
            {
                return false;
            }

            if (Graphic is SpellEffectGraphics.RabiesCarrier or SpellEffectGraphics.RabiesSpread or SpellEffectGraphics.RabiesFade
                && Source is Mobile carrier)
            {
                if (carrier.IsDead) { return false; }
                posX += 19;
                posY -= Math.Clamp((carrier.FrameInfo.Y - 45) / 2, 0, 26);
            }

            ushort hue = Hue;

            if (ProfileManager.CurrentProfile.NoColorObjectsOutOfRange && Distance > World.ClientViewRange)
            {
                hue = Constants.OUT_RANGE_COLOR;
            }
            else if (World.Player.IsDead && ProfileManager.CurrentProfile.EnableBlackWhiteEffect)
            {
                hue = Constants.DEAD_RANGE_COLOR;
            }

            float opacity = Graphic switch
            {
                SpellEffectGraphics.PsychicWardShell => .86f,
                _ when SpellEffectGraphics.IsMiasmaCloud(Graphic) => .72f,
                _ => data.IsTranslucent ? .5f : 1f
            };
            Vector3 hueVec = ShaderHueTranslator.GetHueVector(hue, data.IsPartialHue, opacity, effect: true);

            if (SpellEffectGraphics.IsDruidCharge(Graphic) && Source is Mobile shifter)
            {
                if (shifter.IsDead) { return false; }
                bool maul = Graphic < SpellEffectGraphics.DruidFeralCharge;
                const int period = 1560;
                float phase = (Time.Ticks + shifter.Serial * 13L) % period * (MathHelper.TwoPi / period);
                float side = MathF.Sin(phase);
                posX += (int)MathF.Round(MathF.Cos(phase) * (maul ? 39 : 32));
                posY += (int)MathF.Round(side * 13) - (maul ? 30 : 20);
                // The outer arc crosses in front of the displayed creature.
                depth = shifter.CalculateDepthZ() + (side >= 0 ? 1f : -1f);
                DrawStaticRotated(batcher, AnimationGraphic, posX, posY, 0, hueVec, depth);
                return true;
            }

            if (SpellEffectGraphics.IsMartialOrb(Graphic) && Source is Mobile artist)
            {
                if (artist.IsDead || artist.IsHidden) { return false; }
                int variant = (Graphic - SpellEffectGraphics.MartialOrbs) / SpellEffectGraphics.MartialOrbFrames;
                int count = variant % SpellEffectGraphics.MartialChargeCount + 1;
                int family = variant / SpellEffectGraphics.MartialChargeCount;
                const int period = 1750;
                float phase = (Time.Ticks + artist.Serial * 13L + 293L * family) % period * (MathHelper.TwoPi / period);
                int height = artist is { IsGargoyle: true, IsFlying: true } ? 38 : 26;
                for (int i = 0; i < count; i++)
                {
                    float angle = phase + i * (MathHelper.TwoPi / count);
                    float side = MathF.Sin(angle);
                    int x = posX + (int)MathF.Round(MathF.Cos(angle) * (24 + family * 2));
                    int y = posY + (int)MathF.Round(side * (8 + family)) - height;
                    float layer = artist.CalculateDepthZ() + (side >= 0 ? 1f : -1f);
                    DrawStaticRotated(batcher, AnimationGraphic, x, y, 0, hueVec, layer);
                }
                return true;
            }

            if (Graphic is Sanctuary.SpellEffectGraphics.StaticFieldSmall or Sanctuary.SpellEffectGraphics.StaticFieldMedium
                or Sanctuary.SpellEffectGraphics.StaticFieldLarge or Sanctuary.SpellEffectGraphics.FrostNovaRing
                or Sanctuary.SpellEffectGraphics.NovaRing)
            {
                DrawGroundRing(batcher, posX + 22, posY + 12, hueVec, depth);
                return true;
            }

            if (HolyAuraRadius > 0)
            {
                float progress = Graphic == SpellEffectGraphics.ApocalypseWarning || SpellEffectGraphics.IsSigilField(Graphic)
                    ? 1f : (AnimationGraphic - Graphic + 1) / (float)SpellEffectGraphics.HolyAuraFrames;
                // ClassicUO maps a world tile to a (22, ±22) screen vector.
                float diameter = 44 * MathF.Sqrt(2f) * HolyAuraRadius * progress;
                DrawGroundRing(batcher, posX + 22, posY + 12, hueVec, depth,
                    SpellEffectGraphics.HolyAuraRingHeight / 2 + 4,
                    diameter / SpellEffectGraphics.HolyAuraRingWidth,
                    diameter / SpellEffectGraphics.HolyAuraRingHeight);
                return true;
            }

            if (Source != null)
            {
                depth = Source.CalculateDepthZ() + (shadowVeil || Graphic == SpellEffectGraphics.TaintedFireWard ? -0.1f : 1f);
            }
            else if (Graphic is SpellEffectGraphics.SacrificeImpact or SpellEffectGraphics.SmiteImpact or SpellEffectGraphics.VengeanceImpact
                or SpellEffectGraphics.ZealImpact or SpellEffectGraphics.ChargeImpact or SpellEffectGraphics.WarCryImpact
                or SpellEffectGraphics.LeapAttackImpact or SpellEffectGraphics.WhirlwindImpact
                || SpellEffectGraphics.IsBarbarianStrikeImpact(Graphic))
            {
                // Keep the impact on its contact tile and in front of the target's body.
                posY -= 11;
                depth += 0.25f;
            }

            if (Graphic == Sanctuary.SpellEffectGraphics.BlizzardFall)
            {
                int phase = (AnimationGraphic - Graphic) % Sanctuary.SpellEffectGraphics.ColdFrames;
                DrawStaticRotated(batcher, (ushort)(Sanctuary.SpellEffectGraphics.BlizzardFrost + phase),
                    posX, posY, 0, hueVec, depth - 0.1f);
            }

            switch (Blend)
            {
                case GraphicEffectBlendMode.Multiply:
                    batcher.SetBlendState(_multiplyBlendState.Value);

                    DrawStaticRotated
                    (
                        batcher,
                        AnimationGraphic,
                        posX,
                        posY,
                        AngleToTarget,
                        hueVec,
                        depth
                    );

                    batcher.SetBlendState(null);

                    break;

                case GraphicEffectBlendMode.Screen:
                case GraphicEffectBlendMode.ScreenMore:
                    batcher.SetBlendState(_screenBlendState.Value);

                    DrawStaticRotated
                    (
                        batcher,
                        AnimationGraphic,
                        posX,
                        posY,
                        AngleToTarget,
                        hueVec,
                        depth
                    );

                    batcher.SetBlendState(null);

                    break;

                case GraphicEffectBlendMode.ScreenLess:
                    batcher.SetBlendState(_screenLessBlendState.Value);

                    DrawStaticRotated
                    (
                        batcher,
                        AnimationGraphic,
                        posX,
                        posY,
                        AngleToTarget,
                        hueVec,
                        depth
                    );

                    batcher.SetBlendState(null);

                    break;

                case GraphicEffectBlendMode.NormalHalfTransparent:
                    batcher.SetBlendState(_normalHalfBlendState.Value);

                    DrawStaticRotated
                    (
                        batcher,
                        AnimationGraphic,
                        posX,
                        posY,
                        AngleToTarget,
                        hueVec,
                        depth
                    );

                    batcher.SetBlendState(null);

                    break;

                case GraphicEffectBlendMode.ShadowBlue:
                    batcher.SetBlendState(_shadowBlueBlendState.Value);

                    DrawStaticRotated
                    (
                        batcher,
                        AnimationGraphic,
                        posX,
                        posY,
                        AngleToTarget,
                        hueVec,
                        depth
                    );

                    batcher.SetBlendState(null);

                    break;

                default:
                    //if (Graphic == 0x36BD)
                    //{
                    //    hueVector = ShaderHueTranslator.GetHueVector(0);
                    //    HueVector.X = 0;
                    //    HueVector.Y = ShaderHueTranslator.SHADER_LIGHTS;
                    //    HueVector.Z = 0;
                    //    batcher.SetBlendState(BlendState.Additive);
                    //    base.Draw(batcher, posX, posY);
                    //    batcher.SetBlendState(null);
                    //}
                    //else

                    DrawStaticRotated
                    (
                        batcher,
                        AnimationGraphic,
                        posX,
                        posY,
                        AngleToTarget,
                        hueVec,
                        depth
                    );

                    break;
            }

            //Engine.DebugInfo.EffectsRendered++;


            if (Graphic is >= FlareGraphics.RedFlight and < FlareGraphics.BlueFlight)
            {
                Client.Game.GetScene<GameScene>().AddSoftLight(posX + 22, posY + 22, 62, 0x0033, 0.97f);
            }
            else if (Graphic is >= FlareGraphics.RedBurst and < FlareGraphics.BlueBurst)
            {
                float progress = Math.Clamp((AnimationGraphic - FlareGraphics.RedBurst) / (float)FlareGraphics.BurstFrames, 0f, 1f);
                Client.Game.GetScene<GameScene>().AddSoftLight(posX + 22, posY + 22, 84, 0x0033, 0.98f - progress * 0.58f);
            }
            else if (data.IsLight && Source != null)
            {
                Client.Game.GetScene<GameScene>().AddLight(Source, Source, posX + 22, posY + 22);
            }

            if (Graphic == Sanctuary.SpellEffectGraphics.MeteorWarning
                && Duration - Time.Ticks is >= 0 and <= Sanctuary.SpellEffectGraphics.MeteorFallMilliseconds)
            {
                int remaining = (int)(Duration - Time.Ticks);
                int elapsed = Sanctuary.SpellEffectGraphics.MeteorFallMilliseconds - remaining;
                int frame = Math.Min(Sanctuary.SpellEffectGraphics.MeteorFrames - 1,
                    elapsed / (Sanctuary.SpellEffectGraphics.MeteorFallMilliseconds / Sanctuary.SpellEffectGraphics.MeteorFrames));
                int height = remaining / 3;
                DrawStaticRotated(batcher, (ushort)(Sanctuary.SpellEffectGraphics.MeteorFall + frame),
                    posX - height, posY - height, 0, hueVec, depth + 1f);
            }
            return true;
        }

        private void DrawGroundRing(UltimaBatcher2D batcher, int x, int y, Vector3 hue, float depth,
            int belowPivot = 116, float xScale = 1, float yScale = 1)
        {
            ref readonly var art = ref Client.Game.UO.Arts.GetArt(AnimationGraphic);
            if (art.Texture == null)
            {
                return;
            }

            const int pixelsPerDepthTile = 22;
            const int stripHeight = 8;
            int pivot = art.UV.Height - belowPivot;
            int width = (int)MathF.Round(art.UV.Width * xScale);
            int left = x - width / 2;
            for (int row = 0; row < art.UV.Height; row += stripHeight)
            {
                int height = Math.Min(stripHeight, art.UV.Height - row);
                int relativeY = (int)MathF.Round((row - pivot) * yScale);
                int nextY = (int)MathF.Round((row + height - pivot) * yScale);
                if (nextY <= relativeY) { continue; }
                // Place each strip above its own ground row so forward terrain does not erase the ring.
                float surfaceDepth = depth + (relativeY + nextY) / (2f * pixelsPerDepthTile) + 1.1f;
                batcher.Draw(art.Texture, new Rectangle(left, y + relativeY, width, nextY - relativeY),
                    new Rectangle(art.UV.X, art.UV.Y + row, art.UV.Width, height), hue, 0f,
                    Vector2.Zero, SpriteEffects.None, surfaceDepth);
            }
        }

        public override bool CheckMouseSelection()
        {
            return false;
        }

    }
}
