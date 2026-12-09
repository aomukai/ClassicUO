// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Assets;
using ClassicUO.Utility;
using Sanctuary;

namespace ClassicUO.Game.GameObjects
{
    internal abstract partial class GameEffect : GameObject
    {
        private readonly EffectManager _manager;

        protected GameEffect(World world, EffectManager manager, ushort graphic, ushort hue, int duration, byte speed) : base(world)
        {
            _manager = manager;

            Graphic = graphic;
            Hue = hue;
            AllowedToDraw = CanBeDrawn(world, graphic);
            AlphaHue = 0xFF;
            AnimDataFrame = Client.Game?.UO?.FileManager?.AnimData?.CalculateCurrentGraphic(graphic) ?? default;
            IsEnabled = true;
            AnimIndex = 0;


            speed *= 10;

            if (speed == 0)
            {
                speed = Constants.ITEM_EFFECT_ANIMATION_DELAY;
            }

            if (AnimDataFrame.FrameInterval == 0)
            {
                IntervalInMs = speed;

                // NOTE:
                // tested on outlands with arrows & bolts
                // server sends duration = 50 , a very small amount of time so the arrow will be destroyed suddenly
                // im not sure if this is the right fix, but keep it atm

                // NOTE 2:
                // this fix causes issue with other effects. It makes perma effects. So bad
                //duration = -1;
            }
            else
            {
                IntervalInMs = (uint)(AnimDataFrame.FrameInterval * speed);
            }

            Duration = duration > 0 ? Time.Ticks + duration : -1;
        }

        public bool IsMoving => Target != null || TargetX != 0 && TargetY != 0;

        public bool CanCreateExplosionEffect;
        public ushort AnimationGraphic = 0xFFFF;
        public AnimDataFrame AnimDataFrame;
        public byte AnimIndex;
        public float AngleToTarget;
        public GraphicEffectBlendMode Blend;
        public long Duration = -1;
        public float HolyAuraRadius;
        public uint IntervalInMs;
        public bool IsEnabled;
        public long NextChangeFrameTime;
        public GameObject Source;
        protected GameObject Target;
        protected ushort TargetX;
        protected ushort TargetY;
        protected sbyte TargetZ;


        public override void Update()
        {
            base.Update();


            if (Source != null && Source.IsDestroyed)
            {
                Destroy();

                return;
            }

            if (IsDestroyed)
            {
                return;
            }

            if (IsEnabled)
            {
                if (Duration < Time.Ticks && Duration >= 0)
                {
                    Destroy();
                }
                else if (NextChangeFrameTime < Time.Ticks)
                {
                    if (Graphic == SpellEffectGraphics.FireWallField)
                    {
                        bool lighting = AnimIndex < SpellEffectGraphics.FireFrames;
                        AnimationGraphic = (ushort)(SpellEffectGraphics.FireWallIgnite + AnimIndex++);
                        if (AnimIndex == 2 * SpellEffectGraphics.FireFrames)
                        {
                            AnimIndex = SpellEffectGraphics.FireFrames;
                        }
                        NextChangeFrameTime = Time.Ticks + (lighting ? 50 : 90);
                        return;
                    }

                    int spellFrames = Graphic switch
                    {
                        SpellEffectGraphics.BoneSpearShatter => SpellEffectGraphics.BoneSpearShatterFrames,
                        SpellEffectGraphics.MeteorWarning or SpellEffectGraphics.MeteorImpact or SpellEffectGraphics.MeteorFire
                            => SpellEffectGraphics.MeteorFrames,
                        SpellEffectGraphics.BlizzardFall => SpellEffectGraphics.BlizzardFallFrames,
                        SpellEffectGraphics.BlizzardContact or SpellEffectGraphics.FrozenOrbBurst
                            or SpellEffectGraphics.FrozenOrbContact or SpellEffectGraphics.IceBoltContact
                            or SpellEffectGraphics.IceBlastContact or SpellEffectGraphics.GlacialSpikeBurst
                            or SpellEffectGraphics.FrostNovaRing or SpellEffectGraphics.FrostNovaContact
                            or SpellEffectGraphics.Chilled or SpellEffectGraphics.Frozen or SpellEffectGraphics.ColdCorpseShatter
                            or SpellEffectGraphics.Thaw => SpellEffectGraphics.ColdFrames,
                        SpellEffectGraphics.TeethContact or SpellEffectGraphics.BoneSpiritBurst
                            => SpellEffectGraphics.NecromancerFrames,
                        SpellEffectGraphics.AbyssOpen or SpellEffectGraphics.AbyssField or SpellEffectGraphics.AbyssPull
                            or SpellEffectGraphics.AbyssCollapse => SpellEffectGraphics.AbyssFrames,
                        SpellEffectGraphics.ChargedBoltContact or SpellEffectGraphics.LightningContact
                            or SpellEffectGraphics.ChainLightningContact or SpellEffectGraphics.StaticFieldSmall
                            or SpellEffectGraphics.StaticFieldMedium or SpellEffectGraphics.StaticFieldLarge
                            or SpellEffectGraphics.StaticFieldContact or SpellEffectGraphics.ThunderStormCharge
                            or SpellEffectGraphics.ThunderStormStrike => SpellEffectGraphics.LightningFrames,
                        SpellEffectGraphics.FireBoltContact or SpellEffectGraphics.InfernoContact or SpellEffectGraphics.BlazeCast
                            or SpellEffectGraphics.BlazeField or SpellEffectGraphics.BlazeFade or SpellEffectGraphics.FireWallFade
                            => SpellEffectGraphics.FireFrames,
                        SpellEffectGraphics.NovaRing or SpellEffectGraphics.NovaContact or SpellEffectGraphics.NovaCast
                            or SpellEffectGraphics.TelekinesisCast or SpellEffectGraphics.TelekinesisContact
                            or SpellEffectGraphics.TelekinesisObject or SpellEffectGraphics.TeleportDeparture or SpellEffectGraphics.TeleportArrival
                            => SpellEffectGraphics.UtilityFrames,
                        SpellEffectGraphics.HydraBoltContact => SpellEffectGraphics.UtilityFrames,
                        SpellEffectGraphics.ArrowContact or SpellEffectGraphics.MagicArrowContact or SpellEffectGraphics.GuidedArrowContact
                            or SpellEffectGraphics.FireArrowContact or SpellEffectGraphics.ColdArrowContact or SpellEffectGraphics.IceArrowContact
                            or SpellEffectGraphics.ExplodingArrowBurst or SpellEffectGraphics.FreezingArrowBurst
                            or SpellEffectGraphics.ImmolationArrowIgnition or SpellEffectGraphics.ImmolationArrowField
                            => SpellEffectGraphics.ArrowContactFrames,
                        SpellEffectGraphics.JavelinVenomContact or SpellEffectGraphics.PlagueJavelinBurst
                            or SpellEffectGraphics.PoisonJavelinCloud or SpellEffectGraphics.PlagueJavelinCloud
                            => SpellEffectGraphics.JavelinEffectFrames,
                        SpellEffectGraphics.JabContact or SpellEffectGraphics.FendContact or SpellEffectGraphics.ImpaleContact
                            or SpellEffectGraphics.PowerStrikeContact or SpellEffectGraphics.ImpaleSlow
                            => SpellEffectGraphics.ThrustEffectFrames,
                        >= SpellEffectGraphics.InnerSightCast and <= SpellEffectGraphics.ValkyrieFade
                            => SpellEffectGraphics.AmazonUtilityFrames,
                        _ when SpellEffectGraphics.IsAmazonAvoidance(Graphic) => SpellEffectGraphics.AmazonAvoidanceFrames,
                        >= SpellEffectGraphics.CurseAmplify and <= SpellEffectGraphics.IronMaidenReturn
                            => SpellEffectGraphics.CurseFrames,
                        SpellEffectGraphics.BoneArmorWard or SpellEffectGraphics.BoneArmorBreak or SpellEffectGraphics.CorpseExplosion
                            => SpellEffectGraphics.BoneEffectFrames,
                        SpellEffectGraphics.PoisonAfflicted or SpellEffectGraphics.PoisonDaggerContact
                            or SpellEffectGraphics.PoisonExplosionBloom or SpellEffectGraphics.PoisonNovaCast
                            or SpellEffectGraphics.PoisonClear => SpellEffectGraphics.PoisonFrames,
                        SpellEffectGraphics.SkeletonRise or SpellEffectGraphics.SkeletalMageRise
                            or SpellEffectGraphics.ReviveRise or SpellEffectGraphics.UndeadFade => SpellEffectGraphics.UndeadRitualFrames,
                        _ when SpellEffectGraphics.IsGolemEffect(Graphic) => SpellEffectGraphics.GolemEffectFrames,
                        SpellEffectGraphics.WoundActive or SpellEffectGraphics.WoundFade => SpellEffectGraphics.WoundFrames,
                        _ when SpellEffectGraphics.IsDruidFormEffect(Graphic) => SpellEffectGraphics.DruidFormEffectFrames,
                        SpellEffectGraphics.ShockWaveImpact or SpellEffectGraphics.ShockWaveRelease or SpellEffectGraphics.CombatStun
                            or SpellEffectGraphics.RabiesBite or SpellEffectGraphics.RabiesCarrier
                            or SpellEffectGraphics.RabiesSpread or SpellEffectGraphics.RabiesFade => SpellEffectGraphics.DruidStatusEffectFrames,
                        SpellEffectGraphics.FirestormRelease or SpellEffectGraphics.FissureOpening
                            or SpellEffectGraphics.BoulderBurst or SpellEffectGraphics.BoulderContact => SpellEffectGraphics.DruidGroundFireFrames,
                        SpellEffectGraphics.DruidWindRelease or SpellEffectGraphics.DruidWindContact
                            or SpellEffectGraphics.TwisterFade or SpellEffectGraphics.TornadoFade or SpellEffectGraphics.TornadoPulse
                            or SpellEffectGraphics.HurricaneRelease or SpellEffectGraphics.HurricaneCore or SpellEffectGraphics.HurricaneFade
                            => SpellEffectGraphics.DruidWindFrames,
                        SpellEffectGraphics.ArcticBlastFade or SpellEffectGraphics.ArcticBlastContact
                            or SpellEffectGraphics.CycloneArmorRaise or SpellEffectGraphics.CycloneArmorWard
                            or SpellEffectGraphics.CycloneArmorCatch or SpellEffectGraphics.CycloneArmorBreak
                            => SpellEffectGraphics.DruidColdFrames,
                        _ when SpellEffectGraphics.IsArcticRelease(Graphic) => SpellEffectGraphics.DruidColdFrames,
                        SpellEffectGraphics.VolcanoOpening or SpellEffectGraphics.VolcanoCooling or SpellEffectGraphics.VolcanoLanding
                            or SpellEffectGraphics.ArmageddonRelease or SpellEffectGraphics.ArmageddonAura or SpellEffectGraphics.ArmageddonImpact
                            => SpellEffectGraphics.DruidEruptionFrames,
                        _ when SpellEffectGraphics.IsDruidAnimalAnimation(Graphic) => SpellEffectGraphics.DruidAnimalFrames,
                        _ when SpellEffectGraphics.IsDruidSpiritAnimation(Graphic) => SpellEffectGraphics.DruidSpiritFrames,
                        _ when SpellEffectGraphics.IsDruidVineAnimation(Graphic) => SpellEffectGraphics.DruidVineFrames,
                        _ when SpellEffectGraphics.IsHolyAuraAnimation(Graphic) => SpellEffectGraphics.HolyAuraFrames,
                        _ when SpellEffectGraphics.IsPaladinSpellAnimation(Graphic) => SpellEffectGraphics.PaladinSpellFrames,
                        _ when SpellEffectGraphics.IsPaladinResistanceWard(Graphic) => SpellEffectGraphics.HolyAuraFrames,
                        _ when SpellEffectGraphics.IsPaladinRecoveryAnimation(Graphic) => SpellEffectGraphics.PaladinSpellFrames,
                        SpellEffectGraphics.ConcentrationGuard => SpellEffectGraphics.PaladinSpellFrames,
                        _ when SpellEffectGraphics.IsPaladinOffenseLoop(Graphic) => SpellEffectGraphics.PaladinSpellFrames,
                        _ when SpellEffectGraphics.IsPaladinDefenseAnimation(Graphic) => SpellEffectGraphics.PaladinSpellFrames,
                        _ when SpellEffectGraphics.IsPaladinHostileAuraAnimation(Graphic) => SpellEffectGraphics.HolyAuraFrames,
                        _ when SpellEffectGraphics.IsPaladinMeleeAnimation(Graphic) => SpellEffectGraphics.PaladinSpellFrames,
                        _ when SpellEffectGraphics.IsBarbarianCryAnimation(Graphic) => SpellEffectGraphics.BarbarianCryFrames,
                        _ when SpellEffectGraphics.IsBarbarianCorpseAnimation(Graphic) => SpellEffectGraphics.BarbarianCryFrames,
                        _ when SpellEffectGraphics.IsBarbarianStrikeAnimation(Graphic) => SpellEffectGraphics.BarbarianStrikeFrames,
                        _ when SpellEffectGraphics.IsBarbarianMotionAnimation(Graphic) => SpellEffectGraphics.BarbarianMotionFrames,
                        _ when SpellEffectGraphics.IsBarbarianPairedAnimation(Graphic) => SpellEffectGraphics.BarbarianPairedFrames,
                        _ when SpellEffectGraphics.IsMartialOrb(Graphic) => SpellEffectGraphics.MartialOrbFrames,
                        _ when SpellEffectGraphics.IsMartialAnimation(Graphic) => SpellEffectGraphics.MartialFrames,
                        _ when SpellEffectGraphics.IsDragonAnimation(Graphic) => SpellEffectGraphics.DragonFrames,
                        _ when SpellEffectGraphics.IsAssassinBladeAnimation(Graphic) => SpellEffectGraphics.AssassinBladeFrames,
                        _ when SpellEffectGraphics.IsAssassinShadowAnimation(Graphic) => SpellEffectGraphics.AssassinShadowFrames,
                        _ when SpellEffectGraphics.IsShadowSummonAnimation(Graphic) => SpellEffectGraphics.AssassinShadowFrames,
                        _ when SpellEffectGraphics.IsWarlockDemonAnimation(Graphic) => SpellEffectGraphics.WarlockDemonFrames,
                        _ when SpellEffectGraphics.IsWarlockRitualAnimation(Graphic) => SpellEffectGraphics.WarlockRitualFrames,
                        _ when SpellEffectGraphics.IsWarlockFireAnimation(Graphic) => SpellEffectGraphics.WarlockFireFrames,
                        _ when SpellEffectGraphics.IsSigilAnimation(Graphic) => SpellEffectGraphics.SigilFrames,
                        _ when SpellEffectGraphics.IsMiasmaAnimation(Graphic) => SpellEffectGraphics.MiasmaFrames,
                        _ when SpellEffectGraphics.IsWeaponHexAnimation(Graphic) => SpellEffectGraphics.WeaponHexFrames,
                        _ when SpellEffectGraphics.IsWarlockPsychicAnimation(Graphic) => SpellEffectGraphics.WarlockPsychicFrames,
                        _ when SpellEffectGraphics.IsWarlockBladeAnimation(Graphic) => SpellEffectGraphics.WarlockBladeFrames,
                        _ when SpellEffectGraphics.IsAssassinLobAnimation(Graphic) => SpellEffectGraphics.AssassinLobFrames,
                        SpellEffectGraphics.DeathSentryBurst => SpellEffectGraphics.SentryFrames,
                        _ when SpellEffectGraphics.IsSentryFlash(Graphic) => SpellEffectGraphics.SentryFrames,
                        _ when SpellEffectGraphics.IsSentryCollapse(Graphic) => SpellEffectGraphics.SentryFrames,
                        SpellEffectGraphics.MartialFistsField or SpellEffectGraphics.MartialPhoenixField => SpellEffectGraphics.FireFrames,
                        _ when SpellEffectGraphics.IsEnchantAnimation(Graphic) => SpellEffectGraphics.WardFrames,
                        _ when SpellEffectGraphics.IsWardAnimation(Graphic) => SpellEffectGraphics.WardFrames,
                        _ => 0
                    };
                    if (spellFrames > 0)
                    {
                        bool oneShot = Graphic is not (SpellEffectGraphics.MeteorWarning or SpellEffectGraphics.MeteorFire
                            or SpellEffectGraphics.AbyssField) && !SpellEffectGraphics.IsFireField(Graphic)
                            && !SpellEffectGraphics.IsJavelinCloud(Graphic)
                            && !SpellEffectGraphics.IsAmazonUtilityLoop(Graphic)
                            && !SpellEffectGraphics.IsCurseMark(Graphic)
                            && !SpellEffectGraphics.IsColdStatus(Graphic) && !SpellEffectGraphics.IsSorceressWard(Graphic)
                            && !SpellEffectGraphics.IsDruidCharge(Graphic)
                            && !SpellEffectGraphics.IsMartialOrb(Graphic)
                            && !SpellEffectGraphics.IsDruidSpiritAura(Graphic)
                            && !SpellEffectGraphics.IsPaladinAuraLoop(Graphic)
                            && !SpellEffectGraphics.IsBarbarianCryWard(Graphic)
                            && !SpellEffectGraphics.IsGrimWardBody(Graphic)
                            && !SpellEffectGraphics.IsBarbarianStrikeStatus(Graphic)
                            && !SpellEffectGraphics.IsAssassinShadowLoop(Graphic)
                            && !SpellEffectGraphics.IsShadowSummonVeil(Graphic)
                            && !SpellEffectGraphics.IsWarlockDemonLoop(Graphic)
                            && !SpellEffectGraphics.IsWarlockRitualLoop(Graphic)
                            && !SpellEffectGraphics.IsWarlockFireLoop(Graphic)
                            && !SpellEffectGraphics.IsSigilField(Graphic) && !SpellEffectGraphics.IsSigilMark(Graphic)
                            && !SpellEffectGraphics.IsMiasmaCloud(Graphic)
                            && !SpellEffectGraphics.IsWeaponHexMark(Graphic)
                            && !SpellEffectGraphics.IsWarlockPsychicLoop(Graphic)
                            && Graphic is not (SpellEffectGraphics.WhirlwindSpin or SpellEffectGraphics.FrenzySpeed or SpellEffectGraphics.BladeShieldRing
                                or SpellEffectGraphics.EnchantWard or SpellEffectGraphics.ImpaleSlow
                                or SpellEffectGraphics.BoneArmorWard or SpellEffectGraphics.PoisonAfflicted
                                or SpellEffectGraphics.GolemSlow or SpellEffectGraphics.WoundActive
                                or SpellEffectGraphics.CombatStun or SpellEffectGraphics.RabiesCarrier or SpellEffectGraphics.ShockWebField
                                or SpellEffectGraphics.HurricaneCore or SpellEffectGraphics.CycloneArmorWard
                                or SpellEffectGraphics.ArmageddonAura or SpellEffectGraphics.DireWolfRage or SpellEffectGraphics.RavenBlind);
                        AnimationGraphic = (ushort)(Graphic + AnimIndex);
                        if (AnimIndex < spellFrames - 1) { AnimIndex++; }
                        else if (!oneShot) { AnimIndex = 0; }

                        int interval = Graphic switch
                        {
                            SpellEffectGraphics.BlizzardFall => 40,
                            SpellEffectGraphics.MeteorWarning or SpellEffectGraphics.MeteorImpact
                                => 2 * Constants.ITEM_EFFECT_ANIMATION_DELAY,
                            SpellEffectGraphics.AbyssOpen or SpellEffectGraphics.AbyssField
                                => SpellEffectGraphics.AbyssPulseMilliseconds / SpellEffectGraphics.AbyssFrames,
                            SpellEffectGraphics.StaticFieldSmall or SpellEffectGraphics.StaticFieldMedium
                                or SpellEffectGraphics.StaticFieldLarge or SpellEffectGraphics.ThunderStormStrike
                                => 2 * Constants.ITEM_EFFECT_ANIMATION_DELAY,
                            SpellEffectGraphics.ThunderStormCharge => 3 * Constants.ITEM_EFFECT_ANIMATION_DELAY,
                            SpellEffectGraphics.GlacialSpikeBurst => 90,
                            SpellEffectGraphics.ColdCorpseShatter => 80,
                            SpellEffectGraphics.NovaRing or SpellEffectGraphics.FrostNovaRing => 130,
                            SpellEffectGraphics.EnchantWard => 145,
                            SpellEffectGraphics.NovaCast or SpellEffectGraphics.TelekinesisCast or SpellEffectGraphics.TelekinesisContact
                                or SpellEffectGraphics.TelekinesisObject or SpellEffectGraphics.TeleportDeparture or SpellEffectGraphics.TeleportArrival => 65,
                            SpellEffectGraphics.Chilled or SpellEffectGraphics.Frozen => 120,
                            SpellEffectGraphics.BlazeField => 90,
                            SpellEffectGraphics.ExplodingArrowBurst or SpellEffectGraphics.FreezingArrowBurst
                                or SpellEffectGraphics.ImmolationArrowIgnition => 90,
                            SpellEffectGraphics.ImmolationArrowField => 115,
                            SpellEffectGraphics.PlagueJavelinBurst => 90,
                            SpellEffectGraphics.PoisonJavelinCloud or SpellEffectGraphics.PlagueJavelinCloud => 125,
                            SpellEffectGraphics.ImpaleSlow => 120,
                            _ when SpellEffectGraphics.IsAmazonUtilityLoop(Graphic) => 155,
                            _ when SpellEffectGraphics.IsCurseMark(Graphic) => 130,
                            >= SpellEffectGraphics.CurseCast and <= SpellEffectGraphics.IronMaidenReturn => 75,
                            SpellEffectGraphics.BoneArmorWard => 145,
                            SpellEffectGraphics.BoneArmorBreak => 80,
                            SpellEffectGraphics.CorpseExplosion => 100,
                            SpellEffectGraphics.PoisonAfflicted => 135,
                            SpellEffectGraphics.PoisonDaggerContact => 60,
                            SpellEffectGraphics.PoisonExplosionBloom or SpellEffectGraphics.PoisonNovaCast
                                or SpellEffectGraphics.PoisonClear => 75,
                            SpellEffectGraphics.SkeletonRise or SpellEffectGraphics.SkeletalMageRise
                                or SpellEffectGraphics.ReviveRise or SpellEffectGraphics.UndeadFade => 105,
                            SpellEffectGraphics.GolemSlow => 120,
                            SpellEffectGraphics.WoundActive => 135,
                            SpellEffectGraphics.WoundFade => 95,
                            SpellEffectGraphics.DruidMaulImpact or SpellEffectGraphics.DruidFeralImpact => 70,
                            SpellEffectGraphics.DruidFireClaws or SpellEffectGraphics.DruidHungerBite => 70,
                            SpellEffectGraphics.DruidHungerMana => 100,
                            SpellEffectGraphics.DruidFuryImpact => 45,
                            SpellEffectGraphics.ShockWaveImpact or SpellEffectGraphics.RabiesBite or SpellEffectGraphics.RabiesSpread => 75,
                            SpellEffectGraphics.ShockWaveRelease or SpellEffectGraphics.RabiesFade => 90,
                            SpellEffectGraphics.CombatStun or SpellEffectGraphics.RabiesCarrier => 130,
                            SpellEffectGraphics.FirestormRelease or SpellEffectGraphics.BoulderContact => 70,
                            SpellEffectGraphics.BoulderBurst => 95,
                            SpellEffectGraphics.FissureOpening => 110,
                            SpellEffectGraphics.DruidWindContact or SpellEffectGraphics.TornadoPulse
                                or SpellEffectGraphics.TwisterFade or SpellEffectGraphics.TornadoFade => 65,
                            SpellEffectGraphics.DruidWindRelease or SpellEffectGraphics.HurricaneRelease
                                or SpellEffectGraphics.HurricaneFade => 100,
                            SpellEffectGraphics.HurricaneCore => 150,
                            SpellEffectGraphics.ArcticBlastFade or SpellEffectGraphics.ArcticBlastContact => 63,
                            SpellEffectGraphics.CycloneArmorCatch => 72,
                            SpellEffectGraphics.CycloneArmorRaise or SpellEffectGraphics.CycloneArmorBreak => 94,
                            SpellEffectGraphics.CycloneArmorWard => 145,
                            _ when SpellEffectGraphics.IsArcticRelease(Graphic) => 90,
                            SpellEffectGraphics.VolcanoOpening or SpellEffectGraphics.ArmageddonRelease => 95,
                            SpellEffectGraphics.VolcanoCooling => 125,
                            SpellEffectGraphics.VolcanoLanding => 68,
                            SpellEffectGraphics.ArmageddonImpact => 87,
                            SpellEffectGraphics.ArmageddonAura => 145,
                            SpellEffectGraphics.DireWolfRage or SpellEffectGraphics.RavenBlind => 130,
                            SpellEffectGraphics.RavenContact or SpellEffectGraphics.SpiritWolfContact or SpellEffectGraphics.DireWolfContact
                                or SpellEffectGraphics.GrizzlyContact or SpellEffectGraphics.GrizzlySmite => 65,
                            _ when SpellEffectGraphics.IsDruidAnimalAnimation(Graphic) => 105,
                            SpellEffectGraphics.BarbsRetaliation => 68,
                            _ when SpellEffectGraphics.IsDruidSpiritAura(Graphic) => 150,
                            _ when SpellEffectGraphics.IsDruidSpiritAnimation(Graphic) => 105,
                            SpellEffectGraphics.CreeperPoison => 65,
                            SpellEffectGraphics.VineCorpse or SpellEffectGraphics.CarrionRecovery or SpellEffectGraphics.SolarRecovery => 110,
                            _ when SpellEffectGraphics.IsDruidVineAnimation(Graphic) => 102,
                            SpellEffectGraphics.FanaticismAura => 105,
                            SpellEffectGraphics.VigorAura => 115,
                            _ when SpellEffectGraphics.IsPaladinAuraLoop(Graphic) => 145,
                            _ when SpellEffectGraphics.IsRadiusPulse(Graphic) => 90,
                            _ when SpellEffectGraphics.IsHolyAuraAnimation(Graphic) => 69,
                            SpellEffectGraphics.HeavenFistWarning => 95,
                            SpellEffectGraphics.HeavenFistStrike => 91,
                            SpellEffectGraphics.HolyBoltHeal or SpellEffectGraphics.HeavenFistBurst => 88,
                            _ when SpellEffectGraphics.IsPaladinSpellAnimation(Graphic) => 74,
                            SpellEffectGraphics.MeditationMana => 63,
                            _ when SpellEffectGraphics.IsPaladinRecoveryAnimation(Graphic) => 86,
                            SpellEffectGraphics.ConcentrationGuard => 68,
                            SpellEffectGraphics.ThornsContact or SpellEffectGraphics.HolyShieldBlock => 67,
                            SpellEffectGraphics.HolyShieldRaise or SpellEffectGraphics.HolyShieldFade => 92,
                            SpellEffectGraphics.SanctuaryContact or SpellEffectGraphics.ConvictionContact => 67,
                            SpellEffectGraphics.SacrificeSwing or SpellEffectGraphics.SmiteSwing or SpellEffectGraphics.VengeanceSwing => 65,
                            SpellEffectGraphics.ZealSwing or SpellEffectGraphics.ZealImpact => 47,
                            SpellEffectGraphics.ChargeTrail => 45,
                            SpellEffectGraphics.ConversionLock or SpellEffectGraphics.ConversionFade => 90,
                            _ when SpellEffectGraphics.IsPaladinMeleeAnimation(Graphic) => 76,
                            SpellEffectGraphics.WarCryImpact => 63,
                            _ when SpellEffectGraphics.IsBarbarianCryWard(Graphic) => 155,
                            _ when SpellEffectGraphics.IsBarbarianCryAnimation(Graphic) => 79,
                            _ when SpellEffectGraphics.IsGrimWardBody(Graphic) => 140,
                            SpellEffectGraphics.GrimWardRise => 46,
                            _ when SpellEffectGraphics.IsBarbarianCorpseAnimation(Graphic) => 67,
                            _ when SpellEffectGraphics.IsBarbarianStrikeStatus(Graphic) => 145,
                            _ when SpellEffectGraphics.IsBarbarianStrikeAnimation(Graphic) => 65,
                            SpellEffectGraphics.WhirlwindSpin or SpellEffectGraphics.WhirlwindImpact => 60,
                            _ when SpellEffectGraphics.IsBarbarianMotionAnimation(Graphic) => 67,
                            SpellEffectGraphics.FrenzySpeed => 118,
                            _ when SpellEffectGraphics.IsBarbarianPairedAnimation(Graphic) => 52,
                            _ when SpellEffectGraphics.IsMartialOrb(Graphic) => 118,
                            _ when SpellEffectGraphics.IsMartialAnimation(Graphic) => 64,
                            _ when SpellEffectGraphics.IsDragonSweep(Graphic) => 46,
                            _ when SpellEffectGraphics.IsDragonAnimation(Graphic) => 67,
                            SpellEffectGraphics.BladeShieldRing => 96,
                            SpellEffectGraphics.BladeFuryRelease => 46,
                            _ when SpellEffectGraphics.IsAssassinBladeAnimation(Graphic) => 67,
                            _ when SpellEffectGraphics.IsAssassinShadowLoop(Graphic) => 105,
                            _ when SpellEffectGraphics.IsAssassinShadowAnimation(Graphic) => 68,
                            _ when SpellEffectGraphics.IsShadowSummonCast(Graphic) => 69,
                            _ when SpellEffectGraphics.IsShadowSummonVeil(Graphic) => 130,
                            _ when SpellEffectGraphics.IsShadowSummonAnimation(Graphic) => 104,
                            _ when SpellEffectGraphics.IsWarlockDemonLoop(Graphic) => 140,
                            _ when SpellEffectGraphics.IsWarlockDemonCast(Graphic)
                                || Graphic is SpellEffectGraphics.GoatmanContact or SpellEffectGraphics.DefilerLinkContact => 65,
                            _ when SpellEffectGraphics.IsWarlockDemonAnimation(Graphic) => 104,
                            _ when SpellEffectGraphics.IsWarlockRitualLoop(Graphic) => 128,
                            SpellEffectGraphics.BloodBoilHit or SpellEffectGraphics.BloodBoilSource => 64,
                            _ when SpellEffectGraphics.IsWarlockRitualAnimation(Graphic) => 88,
                            SpellEffectGraphics.ApocalypseWarning => 200,
                            SpellEffectGraphics.ApocalypseEruption => 114,
                            SpellEffectGraphics.FlameWaveField => 90,
                            _ when SpellEffectGraphics.IsWarlockFireAnimation(Graphic) => 72,
                            _ when SpellEffectGraphics.IsSigilField(Graphic) || SpellEffectGraphics.IsSigilMark(Graphic) => 124,
                            SpellEffectGraphics.DeathSigilBurst or SpellEffectGraphics.DeathSigilBurstRing => 100,
                            _ when SpellEffectGraphics.IsSigilAnimation(Graphic) => 83,
                            _ when SpellEffectGraphics.IsMiasmaCloud(Graphic) => 135,
                            _ when SpellEffectGraphics.IsMiasmaAnimation(Graphic) => 81,
                            _ when SpellEffectGraphics.IsWeaponHexMark(Graphic) => 128,
                            _ when SpellEffectGraphics.IsWeaponHexAnimation(Graphic) => 81,
                            _ when SpellEffectGraphics.IsWarlockPsychicLoop(Graphic) => 138,
                            SpellEffectGraphics.EldritchBlastRing => 103,
                            _ when SpellEffectGraphics.IsWarlockPsychicAnimation(Graphic) => 83,
                            SpellEffectGraphics.CleaveContact or SpellEffectGraphics.BladeWarpContact => 72,
                            SpellEffectGraphics.BladeWarpRadius => 95,
                            _ when SpellEffectGraphics.IsWarlockBladeAnimation(Graphic) => 85,
                            SpellEffectGraphics.ShockWebField => 95,
                            _ when SpellEffectGraphics.IsAssassinLobAnimation(Graphic) => 66,
                            _ when SpellEffectGraphics.IsSentryFlash(Graphic) => 60,
                            _ when SpellEffectGraphics.IsSentryCollapse(Graphic) => 215,
                            _ when SpellEffectGraphics.IsDruidCharge(Graphic) => 115,
                            _ when SpellEffectGraphics.IsDruidFormEffect(Graphic) => 105,
                            SpellEffectGraphics.ClayGolemContact or SpellEffectGraphics.IronGolemSpark => 65,
                            _ when SpellEffectGraphics.IsGolemEffect(Graphic) => 105,
                            >= SpellEffectGraphics.InnerSightCast and <= SpellEffectGraphics.ValkyrieFade => 90,
                            SpellEffectGraphics.BlazeCast or SpellEffectGraphics.BlazeFade or SpellEffectGraphics.FireWallFade => 70,
                            _ when SpellEffectGraphics.IsSorceressWard(Graphic) => 145,
                            _ => Constants.ITEM_EFFECT_ANIMATION_DELAY
                        };
                        NextChangeFrameTime = (long)Time.Ticks + interval;
                        return;
                    }

                    int flareFrames = Graphic switch
                    {
                        FlareGraphics.RedBurst or FlareGraphics.BlueBurst => FlareGraphics.BurstFrames,
                        FlareGraphics.RedFlight or FlareGraphics.BlueFlight when IsMoving => FlareGraphics.FlightFrames,
                        _ => 0
                    };
                    if (flareFrames > 0)
                    {
                        AnimationGraphic = (ushort)(Graphic + AnimIndex);
                        AnimIndex = (byte)((AnimIndex + 1) % flareFrames);
                        NextChangeFrameTime = (long)Time.Ticks + FlareGraphics.FrameMilliseconds;
                        return;
                    }

                    if (AnimDataFrame.FrameCount != 0)
                    {
                        unsafe
                        {
                            AnimationGraphic = (ushort) (Graphic + AnimDataFrame.FrameData[AnimIndex]);
                        }

                        AnimIndex++;

                        if (AnimIndex >= AnimDataFrame.FrameCount)
                        {
                            AnimIndex = 0;
                        }
                    }
                    else
                    {
                        AnimationGraphic = Graphic;
                    }

                    NextChangeFrameTime = (long)Time.Ticks + IntervalInMs;
                }
            }
            else
            {
                AnimationGraphic = Graphic;
            }
        }

        protected (ushort x, ushort y, sbyte z) GetSource()
        {
            return Source == null ? (X, Y, Z) : (Source.X, Source.Y, Source.Z);
        }

        protected void CreateExplosionEffect()
        {
            if (CanCreateExplosionEffect)
            {
                (var targetX, var targetY, var targetZ) = GetTarget();

                ushort graphic = Graphic switch
                {
                    FlareGraphics.RedFlight => FlareGraphics.RedBurst,
                    FlareGraphics.BlueFlight => FlareGraphics.BlueBurst,
                    _ => 0x36CB
                };
                int duration = FlareGraphics.IsFlight(Graphic)
                    ? FlareGraphics.BurstFrames * FlareGraphics.FrameMilliseconds
                    : 400;
                FixedEffect effect = new FixedEffect(World, _manager, graphic, Hue, duration, 0);
                effect.Blend = Blend;
                effect.SetSource(targetX, targetY, targetZ);

                _manager.PushToBack(effect);
                if (FlareGraphics.IsFlight(Graphic))
                {
                    int sound = Graphic == FlareGraphics.RedFlight
                        ? SpellEffectSounds.RedFlareImpact
                        : SpellEffectSounds.BlueFlareImpact;
                    Client.Game.Audio.PlaySoundWithDistance(World, sound, targetX, targetY);
                }
            }
        }

        public void SetSource(GameObject source)
        {
            Source = source;
            SetInWorldTile(source.X, source.Y, source.Z);
        }

        public void SetSource(ushort x, ushort y, sbyte z)
        {
            Source = null;

            SetInWorldTile(x, y,z);
        }

        protected (ushort x, ushort y, sbyte z) GetTarget()
        {
            return Target == null ? (TargetX, TargetY, TargetZ) : (Target.X, Target.Y, Target.Z);
        }

        public void SetTarget(GameObject target)
        {
            Target = target;
        }

        public void SetTarget(ushort x, ushort y, sbyte z)
        {
            Target = null;
            TargetX = x;
            TargetY = y;
            TargetZ = z;
        }

        public override void Destroy()
        {
            _manager?.Remove(this);

            AnimIndex = 0;
            Source = null;
            Target = null;
            base.Destroy();
        }
    }
}
