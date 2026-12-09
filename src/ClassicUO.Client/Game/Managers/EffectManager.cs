// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Utility.Logging;
using Microsoft.Xna.Framework;
using Sanctuary;

namespace ClassicUO.Game.Managers
{
    internal sealed class EffectManager : LinkedObject
    {
        private readonly World _world;

        public EffectManager(World world)
        {
            _world = world;
        }

        public void Update()
        {
            for (GameEffect f = (GameEffect) Items; f != null;)
            {
                GameEffect next = (GameEffect) f.Next;

                f.Update();

                if (!f.IsDestroyed && f.Distance > _world.ClientViewRange)
                {
                    f.Destroy();
                }

                f = next;
            }
        }


        public void CreateEffect
        (
            GraphicEffectType type,
            uint source,
            uint target,
            ushort graphic,
            ushort hue,
            ushort srcX,
            ushort srcY,
            sbyte srcZ,
            ushort targetX,
            ushort targetY,
            sbyte targetZ,
            byte speed,
            int duration,
            bool fixedDir,
            bool doesExplode,
            bool hasparticles,
            GraphicEffectBlendMode blendmode
        )
        {
            if (hasparticles)
            {
                Log.Warn("Unhandled particles in an effects packet.");
            }

            GameEffect effect;

            if (type == GraphicEffectType.FixedFrom && SpellEffectGraphics.IsWeaponHexCoat(graphic))
            {
                if (_world.Get(source) is Mobile owner)
                {
                    owner.SetWeaponHex(graphic, (Layer)speed, duration * Constants.ITEM_EFFECT_ANIMATION_DELAY);
                }
                return;
            }

            if (type == GraphicEffectType.FixedFrom
                && (SpellEffectGraphics.IsHydraHeadFrame(graphic) || SpellEffectGraphics.IsBladeSentinelBody(graphic)
                    || SpellEffectGraphics.IsSentryModelFrame(graphic) || graphic == SpellEffectGraphics.SentryModelGone))
            {
                if (_world.Get(source) is Mobile summon)
                {
                    // Summon frames carry the projected position relative to their mobile tile.
                    summon.SetSummonFrame(graphic, speed - 64, duration - 64, new Vector3(srcX, srcY, srcZ));
                }
                return;
            }

            if (type == GraphicEffectType.FixedFrom && SpellEffectGraphics.IsBoneBarrierBodyArt(graphic))
            {
                if (_world.Get(source) is Mobile barrier)
                {
                    barrier.SetBoneBarrierAppearance(graphic);
                }
                return;
            }

            Vector3 groundOffset = Vector3.Zero;
            if (type == GraphicEffectType.FixedXYZ && SpellEffectGraphics.HasFractionalGroundPosition(graphic))
            {
                // These visual samples carry their fractional tile origin in the speed and hue fields.
                groundOffset = new Vector3(speed - SpellEffectGraphics.GroundEffectPositionBias,
                    hue - SpellEffectGraphics.GroundEffectPositionBias, 0);
                hue = 0;
            }

            float holyAuraRadius = 0;
            if (type == GraphicEffectType.FixedXYZ && graphic == SpellEffectGraphics.FireBlastBurst)
            {
                holyAuraRadius = SpellEffectGraphics.FireBlastRadiusSubtiles / 2f;
            }
            else if (type == GraphicEffectType.FixedXYZ && SpellEffectGraphics.IsRadiusPulse(graphic))
            {
                // Radius pulses carry a radius in the hue field and use the source art colors.
                holyAuraRadius = hue / (float)SpellEffectGraphics.HolyAuraRadiusUnitsPerTile;
                hue = 0;
            }

            if (hue != 0)
            {
                hue++;
            }

            duration *= Constants.ITEM_EFFECT_ANIMATION_DELAY;

            if (type == GraphicEffectType.FixedFrom && duration > 0
                && graphic is SpellEffectGraphics.DodgeFlash or SpellEffectGraphics.AvoidFlash
                && _world.Get(source) is Mobile defender)
            {
                defender.BeginAvoidance(graphic);
            }

            bool wardBody = SpellEffectGraphics.IsGrimWardBody(graphic);
            bool renewStatus = type == GraphicEffectType.FixedFrom
                && (SpellEffectGraphics.IsColdStatus(graphic) || SpellEffectGraphics.IsSorceressWard(graphic)
                    || SpellEffectGraphics.IsAmazonUtilityLoop(graphic)
                    || SpellEffectGraphics.IsCurseMark(graphic)
                    || SpellEffectGraphics.IsDruidCharge(graphic)
                    || SpellEffectGraphics.IsMartialOrb(graphic)
                    || SpellEffectGraphics.IsDruidSpiritAura(graphic)
                    || SpellEffectGraphics.IsPaladinAuraLoop(graphic)
                    || SpellEffectGraphics.IsAssassinShadowLoop(graphic)
                    || SpellEffectGraphics.IsShadowSummonVeil(graphic)
                    || SpellEffectGraphics.IsWarlockDemonLoop(graphic)
                    || SpellEffectGraphics.IsWarlockRitualLoop(graphic)
                    || SpellEffectGraphics.IsSigilMark(graphic)
                    || SpellEffectGraphics.IsWeaponHexMark(graphic)
                    || SpellEffectGraphics.IsWarlockPsychicLoop(graphic)
                    || SpellEffectGraphics.IsBarbarianCryWard(graphic)
                    || SpellEffectGraphics.IsBarbarianStrikeStatus(graphic)
                    || graphic is SpellEffectGraphics.WhirlwindSpin or SpellEffectGraphics.FrenzySpeed or SpellEffectGraphics.BladeShieldRing
                    || wardBody
                    || graphic is SpellEffectGraphics.EnchantWard or SpellEffectGraphics.ImpaleSlow or SpellEffectGraphics.HurricaneCore
                        or SpellEffectGraphics.CycloneArmorWard or SpellEffectGraphics.ArmageddonAura
                        or SpellEffectGraphics.DireWolfRage or SpellEffectGraphics.RavenBlind
                        or SpellEffectGraphics.BoneArmorWard or SpellEffectGraphics.PoisonAfflicted
                        or SpellEffectGraphics.GolemSlow or SpellEffectGraphics.WoundActive
                        or SpellEffectGraphics.CombatStun or SpellEffectGraphics.RabiesCarrier);
            bool renewField = type == GraphicEffectType.FixedXYZ
                && (SpellEffectGraphics.IsFireField(graphic) || SpellEffectGraphics.IsJavelinCloud(graphic)
                    || SpellEffectGraphics.IsSigilField(graphic)
                    || SpellEffectGraphics.IsMiasmaCloud(graphic)
                    || graphic is SpellEffectGraphics.BoneBarrierConnector or SpellEffectGraphics.ShockWebField
                        or SpellEffectGraphics.FlameWaveField or SpellEffectGraphics.ApocalypseWarning);
            if (renewStatus || renewField)
            {
                // Keep the animation phase across renewals from the same actor or ground tile.
                for (GameEffect live = (GameEffect)Items; live != null; live = (GameEffect)live.Next)
                {
                    if (live.Graphic == graphic && !live.IsDestroyed
                        && (renewStatus ? live.Source is Entity entity && entity.Serial == source
                            : live.Source == null && live.X == srcX && live.Y == srcY && live.Z == srcZ
                                && ((graphic is not (SpellEffectGraphics.ShockWebField or SpellEffectGraphics.FlameWaveField)
                                        && !SpellEffectGraphics.IsMiasmaCloud(graphic))
                                    || live.Offset == groundOffset)
                                && ((graphic != SpellEffectGraphics.ApocalypseWarning && !SpellEffectGraphics.IsSigilField(graphic))
                                    || live.HolyAuraRadius == holyAuraRadius)))
                    {
                        if (duration > 0)
                        {
                            long until = Time.Ticks + duration;
                            live.Duration = graphic is SpellEffectGraphics.ShockWebField or SpellEffectGraphics.FlameWaveField
                                ? Math.Max(live.Duration, until) : until;
                        }
                        else
                        {
                            live.Destroy();
                        }
                        return;
                    }
                }

                if (duration == 0 || renewStatus && (wardBody ? _world.Get(source) is not Item : _world.Get(source) is not Mobile))
                {
                    return;
                }
            }

            switch (type)
            {
                case GraphicEffectType.Moving:
                    if (graphic <= 0)
                    {
                        return;
                    }

                    // TODO: speed == 0 means run at standard frameInterval got from anim.mul?
                    if (speed == 0)
                    {
                        speed++;
                    }

                    effect = new MovingEffect
                    (
                        _world,
                        this,
                        source,
                        target,
                        srcX,
                        srcY,
                        srcZ,
                        targetX,
                        targetY,
                        targetZ,
                        graphic,
                        hue,
                        fixedDir,
                        duration,
                        speed
                    )
                    {
                        Blend = blendmode,
                        CanCreateExplosionEffect = doesExplode
                    };

                    break;

                case GraphicEffectType.DragEffect:

                    if (graphic <= 0)
                    {
                        return;
                    }

                    if (speed == 0)
                    {
                        speed++;
                    }

                    effect = new DragEffect
                    (
                        _world,
                        this,
                        source,
                        target,
                        srcX,
                        srcY,
                        srcZ,
                        targetX,
                        targetY,
                        targetZ,
                        graphic,
                        hue,
                        duration,
                        speed
                    )
                    {
                        Blend = blendmode,
                        CanCreateExplosionEffect = doesExplode
                    };

                    break;

                case GraphicEffectType.Lightning:
                    effect = new LightningEffect
                    (
                        _world,
                        this,
                        source,
                        srcX,
                        srcY,
                        srcZ,
                        hue
                    );

                    break;

                case GraphicEffectType.FixedXYZ:

                    if (graphic <= 0)
                    {
                        return;
                    }

                    // Avoid simultaneous full sprites from adjacent flight samples.
                    if (graphic is >= SpellEffectGraphics.BoneSpiritFlight and < SpellEffectGraphics.BoneSpiritBurst
                        || SpellEffectGraphics.IsColdProjectile(graphic) || SpellEffectGraphics.IsPaladinProjectileSample(graphic))
                    {
                        duration = 75;
                    }

                    effect = new FixedEffect
                    (
                        _world,
                        this,
                        srcX,
                        srcY,
                        srcZ,
                        graphic,
                        hue,
                        duration,
                        0 //speed [use 50ms]
                    )
                    {
                        Blend = blendmode
                    };

                    break;

                case GraphicEffectType.FixedFrom:

                    if (graphic <= 0)
                    {
                        return;
                    }

                    effect = new FixedEffect
                    (
                        _world,
                        this,
                        source,
                        srcX,
                        srcY,
                        srcZ,
                        graphic,
                        hue,
                        duration,
                        0 //speed [use 50ms]
                    )
                    {
                        Blend = blendmode
                    };

                    break;

                case GraphicEffectType.ScreenFade:
                    Log.Warn("Unhandled 'Screen Fade' effect.");

                    return;

                default:
                    Log.Warn("Unhandled effect.");

                    return;
            }


            if (groundOffset != Vector3.Zero) { effect.Offset = groundOffset; }
            effect.HolyAuraRadius = holyAuraRadius;
            PushToBack(effect);
        }

        public new void Clear()
        {
            GameEffect first = (GameEffect) Items;

            while (first != null)
            {
                LinkedObject n = first.Next;

                first.Destroy();

                first = (GameEffect) n;
            }

            Items = null;
        }
    }
}
