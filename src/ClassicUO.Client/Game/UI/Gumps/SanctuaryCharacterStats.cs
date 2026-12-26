// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.IO;
using ClassicUO.Network;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps;

internal sealed class SanctuaryCharacterStats : Control
{
    private const ushort TextHue = 0x0481;
    private readonly World _world;
    private readonly List<(Label Label, int Right, Func<string> Value)> _rows = new();
    private readonly List<Label> _spend = new();
    private readonly HitBox _attackTooltip;
    private readonly HitBox _defenseTooltip;
    private readonly uint _companion;
    private readonly List<(Label Name, Label Rank, HitBox Hint)> _skillRows = new();
    private (CompanionEquipmentStyle Style, int[] Values)? _companionStats;
    private CompanionSkillStat[] _companionSkills = [];
    private bool _supportsCompanionSkills;
    private uint _nextCompanionPoll, _lastCompanionUpdate;
    private uint _refresh;

    public SanctuaryCharacterStats(World world, uint companion = 0)
    {
        _world = world;
        _companion = companion;
        AcceptMouseInput = false;
        WantUpdateSize = false;
        if (companion != 0)
        {
            _nextCompanionPoll = Time.Ticks;
            BuildCompanionRows();
            Refresh();
            return;
        }
        var player = world.Player;

        const int left = 244, right = 432;
        Heading(left, 70, "Attributes");
        Attribute(left, 98, "Strength", StatField.Strength, () => player.Strength,
            "Weapon damage, equipment requirements and carrying capacity.");
        Attribute(left, 117, "Dexterity", StatField.Dexterity, () => player.Dexterity,
            "Attack rating and defense. Helps bows, throwing weapons and daggers.");
        Attribute(left, 136, "Energy", StatField.Energy, () => player.Intelligence, "Increases mana.");
        Attribute(left, 155, "Vitality", StatField.Vitality, () => null, "Increases life and stamina.");
        Row(left, 174, "Unspent points", () => ClassValue(StatField.Points));

        Heading(left, 207, "Resources");
        Row(left, 232, "Life", () => $"{player.Hits} / {player.HitsMax}");
        Row(left, 252, "Mana", () => $"{player.Mana} / {player.ManaMax}");
        Row(left, 272, "Stamina", () => $"{player.Stamina} / {player.StaminaMax}");
        Row(left, 292, "Weight", () => $"{player.Weight} / {player.WeightMax}");
        Row(left, 312, "Followers", () => $"{player.Followers} / {player.FollowersMax}");
        Row(left, 332, "Gold", () => player.Gold.ToString());

        Heading(right, 70, "Combat");
        Row(right, 98, "Attack damage", () => ClassStatsClient.Ready
            ? $"{ClassStatsClient.Get(StatField.DamageMin)}–{ClassStatsClient.Get(StatField.DamageMax)}"
            : $"{player.DamageMin}–{player.DamageMax}");
        Row(right, 117, "Attack rating", () => ClassValue(StatField.AttackRating));
        Row(right, 136, "Defense", () => ClassValue(StatField.Defense));
        _attackTooltip = Add(new HitBox(right, 115, 158, 18, alpha: 0.06f));
        _defenseTooltip = Add(new HitBox(right, 134, 158, 18, alpha: 0.06f));
        Row(right, 155, "Attack speed", () => ClassValue(StatField.Ias, "%"));
        Row(right, 174, "Cast rate", () => ClassValue(StatField.Fcr, "%"));
        Row(right, 193, "Magic find", () => ClassValue(StatField.MagicFind, "%"));

        Heading(right, 225, "Resistances");
        Row(right, 250, "Fire", () => $"{player.FireResistance} / {ClassStatsClient.ResistanceCap(0)}");
        Row(right, 270, "Cold", () => $"{player.ColdResistance} / {ClassStatsClient.ResistanceCap(1)}");
        Row(right, 290, "Poison", () => $"{player.PoisonResistance} / {ClassStatsClient.ResistanceCap(2)}");
        Row(right, 310, "Lightning", () => $"{player.EnergyResistance} / {ClassStatsClient.ResistanceCap(3)}");
        Refresh();
    }

    private const int CompanionAttributesX = 244;

    private void BuildCompanionRows()
    {
        const int left = CompanionAttributesX, right = 432;
        Heading(left, 70, "Attributes");
        Row(left, 98, "Level", () => CompanionValue(CompanionStatField.Level));
        Row(left, 117, "Strength", () => CompanionValue(CompanionStatField.Strength));
        Row(left, 136, "Dexterity", () => CompanionValue(CompanionStatField.Dexterity));
        Row(left, 155, "Life", () => _companionStats.HasValue
            ? $"{CompanionValue(CompanionStatField.Life)} / {CompanionValue(CompanionStatField.MaximumLife)}" : "—");

        Row(left, 174, "Weapon", () => _companionStats?.Style switch
        {
            CompanionEquipmentStyle.Bow => "Bows",
            CompanionEquipmentStyle.Crossbow => "Crossbows",
            CompanionEquipmentStyle.Sword => "Swords",
            CompanionEquipmentStyle.MaceAndShield => "Maces and shields",
            CompanionEquipmentStyle.DualTwoHandedSwords => "Two-handed swords, up to two",
            CompanionEquipmentStyle.NinjaWeapons => "Ninja weapons",
            CompanionEquipmentStyle.TwoHandedSwords => "Two-handed swords",
            CompanionEquipmentStyle.Staff => "Staves",
            _ => "—"
        });
        Row(left, 193, "Armour", () => _companionStats?.Style switch
        {
            CompanionEquipmentStyle.Bow or CompanionEquipmentStyle.Crossbow
                or CompanionEquipmentStyle.MaceAndShield or CompanionEquipmentStyle.DualTwoHandedSwords => "Up to medium",
            CompanionEquipmentStyle.Sword or CompanionEquipmentStyle.NinjaWeapons or CompanionEquipmentStyle.TwoHandedSwords => "Any weight",
            _ => "—"
        });

        Heading(left, 217, "Skills");
        for (int i = 0; i < CompanionStatProtocol.MaxSkills; i++)
        {
            int y = 243 + i * 18;
            var name = Add(new Label("", true, TextHue, font: 1) { X = left, Y = y, IsVisible = false });
            var rank = Add(new Label("", true, TextHue, font: 1) { Y = y, IsVisible = false });
            var hint = Add(new HitBox(left, y, 158, 18, alpha: 0f) { IsVisible = false });
            _skillRows.Add((name, rank, hint));
        }

        Heading(right, 70, "Combat");
        Row(right, 98, "Weapon damage", () => _companionStats is { } stats && stats.Values[(int)CompanionStatField.DamageMax] > 0
            ? $"{CompanionValue(CompanionStatField.DamageMin)}–{CompanionValue(CompanionStatField.DamageMax)}" : "—");
        Add(new HitBox(right, 96, 158, 18, "Basic weapon damage before critical hits and target mitigation.", 0.06f));
        Row(right, 117, "Attack rating", () => CompanionValue(CompanionStatField.AttackRating));
        Row(right, 136, "Defense", () => CompanionValue(CompanionStatField.Defense));
        Row(right, 155, "Attack speed bonus", () => CompanionValue(CompanionStatField.AttackSpeed, "%"));
        Row(right, 174, "Hit recovery", () => CompanionValue(CompanionStatField.RecoveryFrames, " frames"));
        Row(right, 193, "Block chance", () => CompanionValue(CompanionStatField.BlockChance, "%"));

        Heading(right, 225, "Resistances");
        string cap = $" / {CompanionStatProtocol.ResistanceCap}";
        Row(right, 250, "Fire", () => CompanionValue(CompanionStatField.Fire, cap));
        Row(right, 270, "Cold", () => CompanionValue(CompanionStatField.Cold, cap));
        Row(right, 290, "Poison", () => CompanionValue(CompanionStatField.Poison, cap));
        Row(right, 310, "Lightning", () => CompanionValue(CompanionStatField.Lightning, cap));
    }

    private string CompanionValue(CompanionStatField field, string suffix = "") =>
        _companionStats is { } stats ? stats.Values[(int)field] + suffix : "—";

    internal static void ReceiveCompanion(World world, ref StackDataReader reader)
    {
        if (!world.InGame || world.Player == null || reader.Remaining == 0)
            return;

        byte version = reader.ReadUInt8();
        if (version == CompanionStatProtocol.VitalsVersion)
        {
            SanctuaryAvatarHealthGump.ReceiveVitals(world, ref reader);
            return;
        }
        if (reader.Remaining < CompanionStatProtocol.SnapshotLength - 6)
            return;

        bool includesSkills = version == CompanionStatProtocol.Version;
        if (version is not (CompanionStatProtocol.Version or CompanionStatProtocol.LegacyVersion)
            || (includesSkills ? reader.Remaining <= CompanionStatProtocol.SnapshotLength - 6
                : reader.Remaining != CompanionStatProtocol.SnapshotLength - 6))
            return;

        uint serial = reader.ReadUInt32BE();
        if (serial != world.Player.SanctuaryStoryCompanion || UIManager.GetGump<PaperDollGump>(serial) is not { } gump)
            return;

        var style = (CompanionEquipmentStyle)reader.ReadUInt8();
        if (!Enum.IsDefined(style))
            return;
        var values = new int[CompanionStatProtocol.Values];
        for (int i = 0; i < values.Length; i++)
            values[i] = reader.ReadInt32BE();
        int count = includesSkills ? reader.ReadUInt8() : 0;
        if (count > CompanionStatProtocol.MaxSkills || reader.Remaining != count * CompanionStatProtocol.SkillLength)
            return;

        var skills = new CompanionSkillStat[count];
        for (int i = 0; i < skills.Length; i++)
        {
            var ability = (CombatAbility)reader.ReadUInt8();
            int rank = reader.ReadUInt8();
            skills[i] = new(ability, rank, reader.ReadInt32BE(), reader.ReadInt32BE(), reader.ReadInt32BE());
        }
        gump.SetCompanionStats(style, values, skills, includesSkills);
    }

    internal void SetCompanionStats(CompanionEquipmentStyle style, int[] values, CompanionSkillStat[] skills, bool includesSkills)
    {
        _companionStats = (style, values);
        _lastCompanionUpdate = Time.Ticks;
        _supportsCompanionSkills |= includesSkills;
        SetCompanionSkills(skills);
        Refresh();
    }

    private void SetCompanionSkills(CompanionSkillStat[] skills)
    {
        if (skills.AsSpan().SequenceEqual(_companionSkills))
            return;

        _companionSkills = skills;
        for (int i = 0; i < _skillRows.Count; i++)
        {
            var (name, rank, hint) = _skillRows[i];
            name.IsVisible = rank.IsVisible = hint.IsVisible = i < skills.Length;
            if (i >= skills.Length)
                continue;

            var skill = skills[i];
            name.Text = skill.Ability == MysticSkillRows.Mysticism ? (CompanionMysticismSpell)skill.First switch
            {
                CompanionMysticismSpell.NetherBolt => "Nether Bolt",
                CompanionMysticismSpell.Bombard => "Bombard",
                CompanionMysticismSpell.CleansingWinds => "Cleansing Winds",
                CompanionMysticismSpell.HailStorm => "Hail Storm",
                _ => "Mysticism"
            } : SkillName(skill.Ability);
            bool fixedMove = skill.Ability is MysticSkillRows.Mysticism or NinjaSkillRows.Smoke or NinjaSkillRows.Jump or NinjaSkillRows.Backstab or NinjaSkillRows.Mirror
                or RoninSkillRows.Counter or RoninSkillRows.Confidence or RoninSkillRows.Momentum or RoninSkillRows.Execution;
            rank.Text = fixedMove ? "" : skill.Rank > 0 ? $"Rank {skill.Rank}" : $"Level {skill.First}";
            rank.X = CompanionAttributesX + 158 - rank.Width;
            string details = skill.Rank > 0 ? SkillDetails(skill) : $"Unlocks when Iolo reaches level {skill.First}.";
            hint.SetTooltip(fixedMove ? $"{name.Text}\n{details}" : $"{name.Text} · {rank.Text}\n{details}", 320);
        }
    }

    private static string SkillName(CombatAbility ability) => ability switch
    {
        CombatAbility.FrozenArmor => "Frozen Armour",
        CombatAbility.ThunderStorm => "Thunder Storm",
        NinjaSkillRows.Smoke => "Smoke Bomb",
        NinjaSkillRows.Jump => "Shadow Jump",
        NinjaSkillRows.Backstab => "Backstab",
        NinjaSkillRows.Mirror => "Mirror Image",
        CombatAbility.ClawMastery => "Claw Mastery",
        CombatAbility.WeaponBlock => "Weapon Block",
        RoninSkillRows.Parry => "Sword Parry",
        RoninSkillRows.Lightning => "Lightning Strike",
        RoninSkillRows.Counter => "Counter Attack",
        RoninSkillRows.Confidence => "Confidence",
        RoninSkillRows.Momentum => "Momentum Strike",
        RoninSkillRows.Execution => "Honorable Execution",
        CombatAbility.MagicArrow => "Magic Arrow",
        CombatAbility.ColdArrow => "Cold Arrow",
        CombatAbility.GuidedArrow => "Guided Arrow",
        CombatAbility.IronSkin => "Iron Skin",
        CombatAbility.SwordMastery => "Sword Mastery",
        CombatAbility.HolyShield => "Holy Shield",
        CombatAbility.Fanaticism => "Fanaticism Aura",
        CombatAbility.Conviction => "Conviction Aura",
        CombatAbility.InnerSight => "Inner Sight",
        CombatAbility.MultipleShot => "Multiple Shot",
        CombatAbility.CriticalStrike => "Critical Strike",
        CombatAbility.LeapAttack => "Leap Attack",
        CombatAbility.NaturalResistance => "Natural Resistance",
        CombatAbility.IncreasedSpeed => "Increased Speed",
        CombatAbility.BattleOrders => "Battle Orders",
        _ => ability.ToString()
    };

    private static string SkillDetails(CompanionSkillStat skill) => skill.Ability switch
    {
        MysticSkillRows.Mysticism => (CompanionMysticismSpell)skill.First switch
        {
            CompanionMysticismSpell.NetherBolt => $"A bolt of chaos dealing {skill.Second} base damage of a randomly chosen element.",
            CompanionMysticismSpell.Bombard => $"A stone impact deals {skill.Second} base physical damage and briefly immobilizes the target.",
            CompanionMysticismSpell.CleansingWinds => $"Cleanses and restores up to {skill.Second} base life to nearby allies around the patient.",
            CompanionMysticismSpell.HailStorm => $"Hail deals {skill.Second} base cold damage to each enemy within two tiles of the target.",
            _ => ""
        },
        CombatAbility.FrozenArmor => $"Always active. Grants +{skill.First}% defense and freezes a melee attacker that deals physical damage.",
        CombatAbility.ThunderStorm => $"Lightning periodically strikes a nearby foe for {skill.First}–{skill.Second} base damage and stuns it for one second.",
        NinjaSkillRows.Smoke => "Vanishes within seven tiles to ambush. Below half life, drinks a potion if available and reappears beside the Avatar to throw shuriken until recovered.",
        NinjaSkillRows.Jump => "From concealment, jumps to a clear spot beside her opponent.",
        NinjaSkillRows.Backstab => "A landed ambush strips the enemy of defense for three seconds. Allies can use the opening.",
        NinjaSkillRows.Mirror => "Maintains a double of her current form nearby in combat. It can intercept an incoming attack and disappear.",
        CombatAbility.ClawMastery => $"With kama, sai, tessen or Assassin claws, gains +{skill.First}% attack rating, +{skill.Second}% damage and {skill.Third}% chance of double physical damage.",
        CombatAbility.WeaponBlock => $"With two ninja weapons equipped, has a {skill.First}% chance to block while standing still.",
        RoninSkillRows.Parry => $"With both hands on a sword, parries {skill.First}% of incoming melee hits.",
        RoninSkillRows.Lightning => $"A precise sword strike with +{skill.First}% attack rating.",
        RoninSkillRows.Counter => "Can answer a melee parry with an immediate sword strike.",
        RoninSkillRows.Confidence => "When wounded, regenerates life. Parries during Confidence also restore life and stamina.",
        RoninSkillRows.Momentum => $"A landed hit can carry into another enemy fighting him for {skill.First}% weapon damage.",
        RoninSkillRows.Execution => $"Finishes an enemy below 10% life. On a kill, regenerates {skill.First}% maximum life per second and gains +{skill.Second}% attack speed for {skill.Third} seconds.",
        CombatAbility.IronSkin => $"Passive. Increases defense by {skill.First}%.",
        CombatAbility.Shout => $"Gives Wolfgang and nearby allies +{skill.First}% defense for {Seconds(skill.Second)}. Can draw nearby enemies to him.",
        CombatAbility.SwordMastery => $"Passive with a sword. +{skill.First}% attack rating, +{skill.Second}% damage, and a {skill.Third}% chance to deal double physical damage.",
        CombatAbility.HolyShield => $"Always active with a usable shield. +{skill.First}% defense and +{skill.Second} percentage points of block chance, up to the 75% block cap.",
        CombatAbility.Charge => $"Rushes an enemy with {skill.First:+0;-0;0}% attack rating and {skill.Second:+0;-0;0}% physical damage.",
        CombatAbility.Smite => $"Strikes with her shield at {skill.First:+0;-0;0}% shield damage and stuns for up to {Seconds(skill.Second)}.",
        CombatAbility.Fanaticism => $"Grants {skill.First}% attack speed and {skill.Second}% attack rating. Celeste gains {skill.Third}% weapon damage. Nearby allies receive a smaller damage bonus.",
        CombatAbility.Conviction => $"Reduces nearby enemies' defense by {Math.Abs(skill.First)}% and their fire, cold and lightning resistance by up to {Math.Abs(skill.Second)} points.",
        CombatAbility.Zeal => $"Makes up to {skill.First} rapid strikes with {skill.Second:+0;-0;0}% attack rating and {skill.Third:+0;-0;0}% physical damage.",
        CombatAbility.Dodge => $"{skill.First}% chance to avoid a melee hit while standing still.",
        CombatAbility.Avoid => $"{skill.First}% chance to avoid a missile while standing still.",
        CombatAbility.Evade => $"{skill.First}% chance to avoid a melee hit or missile while moving.",
        CombatAbility.GuidedArrow => $"Bypasses the attack rating roll and adds {skill.First}% physical damage.",
        CombatAbility.InnerSight => $"Reduces the defense of nearby enemies by {skill.First} for {Seconds(skill.Second)}.",
        CombatAbility.Strafe => $"Fires {skill.Second}–{skill.Third} arrows in succession, depending on how many enemies are in range. Physical damage modifier per arrow {skill.First:+0;-0;0}%.",
        CombatAbility.MultipleShot => $"Fires at up to {skill.First} different enemies. Each arrow deals 75% of normal physical damage.",
        CombatAbility.MagicArrow => $"Converts {skill.First}% of the shot's physical damage to magic and adds {Range(skill.Second, skill.Third)} physical damage.",
        CombatAbility.ColdArrow => $"Chills the target, converts {skill.First}% of physical damage to cold, and adds {Range(skill.Second, skill.Third)} cold damage.",
        CombatAbility.Frenzy => "Strikes with both axes. Successful hits build charges that increase movement and attack speed.",
        CombatAbility.LeapAttack => "Leaps at an enemy, damages nearby foes on landing, then strikes with his axe.",
        CombatAbility.Stun => $"A weapon strike that can stun an enemy for up to {Seconds(skill.First)}.",
        CombatAbility.Concentrate => $"An uninterruptible sword strike with +{skill.Second}% attack rating and +{skill.Third}% damage. Grants +{skill.First}% defense during the swing.",
        CombatAbility.CriticalStrike => $"Each landed arrow has a {skill.First}% chance to deal double physical damage.",
        CombatAbility.NaturalResistance => $"Passive. Adds {skill.First} points to fire, cold, lightning, and poison resistance.",
        CombatAbility.IncreasedSpeed => $"Passive. Increases movement speed by {skill.First}%.",
        CombatAbility.BattleOrders => $"Always active. Grants Grind and nearby allies +{skill.First}% maximum life, mana, and stamina.",
        _ => ""
    };

    private static string Seconds(int milliseconds) => $"{milliseconds / 1000.0:0.#} seconds";
    private static string Range(int minimum, int maximum) => minimum == maximum ? minimum.ToString() : $"{minimum}–{maximum}";

    private void PollCompanion()
    {
        if (!IsVisible || !_world.InGame || unchecked((int)(Time.Ticks - _nextCompanionPoll)) < 0)
            return;

        _nextCompanionPoll = Time.Ticks + StatProtocol.PollMs;
        if (unchecked((int)(Time.Ticks - _lastCompanionUpdate)) >= StatProtocol.PollMs * 3)
        {
            _companionStats = null;
            SetCompanionSkills([]);
        }

        RequestCompanion(_companion, CompanionStatRequest.Snapshot, CompanionStatProtocol.Version);
        if (!_supportsCompanionSkills)
            RequestCompanion(_companion, CompanionStatRequest.Snapshot);
    }

    internal static void RequestCompanion(uint serial, CompanionStatRequest request, byte version = CompanionStatProtocol.LegacyVersion)
    {
        using var writer = new StackDataWriter(CompanionStatProtocol.RequestLength);
        writer.WriteUInt8(0xBF);
        writer.WriteUInt16BE(CompanionStatProtocol.RequestLength);
        writer.WriteUInt16BE(CompanionStatProtocol.SubCommand);
        writer.WriteUInt8(version);
        writer.WriteUInt8((byte)request);
        writer.WriteUInt32BE(serial);
        NetClient.Socket.Send(writer.BufferWritten);
    }

    private static string ClassValue(StatField stat, string suffix = "") =>
        ClassStatsClient.Ready ? ClassStatsClient.Get(stat) + suffix : "—";

    private void Heading(int x, int y, string name)
    {
        Add(new Label(name, true, TextHue, font: 0) { X = x, Y = y });
        Add(new Line(x, y + 21, 158, 1, 0xFF406989) { AcceptMouseInput = false });
    }

    private void Row(int x, int y, string name, Func<string> read, int width = 158)
    {
        Add(new Label(name, true, TextHue, font: 1) { X = x, Y = y });
        var value = Add(new Label("", true, TextHue, font: 1) { Y = y });
        _rows.Add((value, x + width, read));
    }

    private void Attribute(int x, int y, string name, StatField stat, Func<int?> fallback, string tooltip)
    {
        Row(x, y, name, () => ClassStatsClient.Ready ? ClassValue(stat) : fallback()?.ToString() ?? "—", 132);
        var plus = Add(new Label("+", true, 0x0035, font: 1) { X = x + 146, Y = y });
        var hit = Add(new HitBox(x, y - 2, 158, 18, tooltip, 0.06f));
        hit.MouseUp += (_, args) =>
        {
            if (args.Button == MouseButtonType.Left && !_world.TargetManager.IsTargeting && !_world.Player.IsDead
                && !Client.Game.UO.GameCursor.ItemHold.Enabled)
            {
                ClassStatsClient.Spend((CharacterStat)stat);
                Mouse.CancelDoubleClick = true;
            }
        };
        _spend.Add(plus);
    }

    public override void Update()
    {
        if (_companion != 0)
            PollCompanion();
        if (unchecked((int)(Time.Ticks - _refresh)) >= 0)
            Refresh();
        base.Update();
    }

    private void Refresh()
    {
        _refresh = Time.Ticks + 200;
        foreach (var (label, right, value) in _rows)
        {
            string text = value();
            if (label.Text != text)
                label.Text = text;
            label.X = right - label.Width;
        }

        if (_companion != 0)
            return;

        string monster = ClassStatsClient.LastMonster;
        SetTooltip(_attackTooltip, monster == null ? "Your chance to hit appears after you fight a monster."
            : $"Chance to hit {monster}: {ClassStatsClient.ChanceToHit}%");
        SetTooltip(_defenseTooltip, monster == null ? "A monster's chance to hit you appears after you fight it."
            : $"Chance for {monster} to hit you: {ClassStatsClient.ChanceToBeHit}%");

        bool canSpend = ClassStatsClient.Ready && ClassStatsClient.Get(StatField.Points) > 0 && !_world.Player.IsDead;
        foreach (var control in _spend)
            control.IsVisible = canSpend;
    }

    private static void SetTooltip(HitBox control, string text)
    {
        if (!Equals(control.Tooltip, text))
            control.SetTooltip(text, 260);
    }
}
