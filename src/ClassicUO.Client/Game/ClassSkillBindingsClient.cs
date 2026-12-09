// SPDX-License-Identifier: BSD-2-Clause
using System;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.IO;
using ClassicUO.Network;
using Sanctuary;

namespace ClassicUO.Game;

internal static class ClassSkillBindingsClient
{
    private static readonly CombatAbility[] _quick = new CombatAbility[SkillBindingProtocol.Slots];
    private static uint _sequence, _nextPoll;
    private static ushort _lowMana;
    private static readonly byte[] _available = new byte[ClassAbilities.MaskBytes];
    public static DiabloClass Class { get; private set; }
    public static CombatAbility Left { get; private set; }
    public static CombatAbility Right { get; private set; }
    public static NecromancerSummonCounts? Summons { get; private set; }
    public static DruidSummonCounts? DruidSummons { get; private set; }
    public static WarlockSummonCounts? WarlockSummons { get; private set; }
    public static bool Ready { get; private set; }
    public static bool Available(CombatAbility ability) => ability == CombatAbility.None || SkillBindingProtocol.ValidQuick(ability) && (_available[(int)ability / 8] & 1 << ((int)ability % 8)) != 0;
    public static bool LowMana(int slot) => (_lowMana & 1 << slot) != 0;
    public static CombatAbility Quick(int slot) => _quick[slot];
    public static void Reset()
    {
        _lowMana = 0;
        Summons = null;
        DruidSummons = null;
        WarlockSummons = null;
        Array.Clear(_quick); _sequence = 0; Array.Clear(_available); _nextPoll = Time.Ticks; Ready = false; Class = default;
        UIManager.GetGump<ClassSkillBarGump>()?.Dispose(); UIManager.GetGump<ClassSkillsPanelGump>()?.Dispose();
    }
    public static void Update(World world)
    {
        if (!ClassCombatClient.Enabled) { return; }
        if (Ready && UIManager.GetGump<ClassSkillBarGump>() == null) { UIManager.Add(new ClassSkillBarGump(world)); }
        if (unchecked((int)(Time.Ticks - _nextPoll)) >= 0)
        {
            _nextPoll = Time.Ticks + SkillBindingProtocol.PollMs;
            Send(SkillBindingRequest.Poll, SkillBindingProtocol.SummonCountsPollFlag | SkillBindingProtocol.UtilityBindingsPollFlag | SkillBindingProtocol.SkinningPollFlag,
                Class == DiabloClass.Druid ? SkillBindingProtocol.DruidGrizzlyCountsCapability : SkillBindingProtocol.ExtendedSummonCountsCapability);
        }
    }
    public static void TogglePanel(World world)
    {
        if (!Ready) { return; }
        if (UIManager.GetGump<ClassSkillsPanelGump>() is { } panel) { panel.Dispose(); }
        else { UIManager.Add(new ClassSkillsPanelGump(world)); }
    }
    public static void Key(World world, int slot)
    {
        if (!Ready) { return; }
        if (UIManager.GetGump<ClassSkillsPanelGump>()?.Hovered is { } hovered)
        { Send(SkillBindingRequest.Quick, slot, hovered); return; }
        var ability = Quick(slot);
        if (ability != CombatAbility.None && Available(ability)) { ClassCombatClient.QuickCast(world, slot, ability); }
    }
    public static void Send(SkillBindingRequest request, int slot = 0, CombatAbility ability = CombatAbility.None)
    {
        if (!ClassCombatClient.Enabled || slot is < 0 or >= SkillBindingProtocol.Slots) { return; }
        var writer = new StackDataWriter(SkillBindingProtocol.RequestLength);
        writer.WriteUInt8(0xBF); writer.WriteUInt16BE(SkillBindingProtocol.RequestLength); writer.WriteUInt16BE(SkillBindingProtocol.SubCommand);
        writer.WriteUInt8(SkillBindingProtocol.Version); writer.WriteUInt8((byte)request); writer.WriteUInt32BE(++_sequence);
        writer.WriteUInt8((byte)Class); writer.WriteUInt8((byte)slot); writer.WriteUInt8((byte)ability);
        NetClient.Socket.Send(writer.BufferWritten); writer.Dispose();
    }
    public static void Use(int slot, CombatAbility ability, uint serial, ushort x, ushort y, sbyte z)
    {
        var writer = new StackDataWriter(SkillBindingProtocol.UseLength);
        writer.WriteUInt8(0xBF); writer.WriteUInt16BE(SkillBindingProtocol.UseLength); writer.WriteUInt16BE(SkillBindingProtocol.SubCommand);
        writer.WriteUInt8(SkillBindingProtocol.Version); writer.WriteUInt8((byte)SkillBindingRequest.Use); writer.WriteUInt32BE(++_sequence);
        writer.WriteUInt8((byte)Class); writer.WriteUInt8((byte)slot); writer.WriteUInt8((byte)ability);
        writer.WriteUInt32BE(serial); writer.WriteUInt16BE(x); writer.WriteUInt16BE(y); writer.WriteUInt8((byte)z);
        NetClient.Socket.Send(writer.BufferWritten); writer.Dispose();
    }
    public static void Receive(World world, ref StackDataReader reader)
    {
        if (!world.InGame)
            return;
        int length = reader.Remaining + 5;
        byte version = length switch
        {
            SkillBindingProtocol.ExtendedSummonStateLength => SkillBindingProtocol.ExtendedSummonStateVersion,
            SkillBindingProtocol.SummonStateLength => SkillBindingProtocol.SummonStateVersion,
            SkillBindingProtocol.StateLength => SkillBindingProtocol.Version,
            SkillBindingProtocol.LegacyStateLength => SkillBindingProtocol.LegacyVersion,
            _ => 0
        };
        if (version == 0 || reader.ReadUInt8() != version)
            return;
        uint ack = reader.ReadUInt32BE();
        if (unchecked((int)(ack - _sequence)) < 0) { return; }
        var id = (DiabloClass)reader.ReadUInt8(); var left = (CombatAbility)reader.ReadUInt8(); var right = (CombatAbility)reader.ReadUInt8();
        Span<byte> available = stackalloc byte[ClassAbilities.MaskBytes];
        for (int i = 0; i < available.Length; i++) { available[i] = reader.ReadUInt8(); }
        if (!DiabloClasses.TryFromWire((int)id, out _) || !ClassAbilities.Valid(left) || !ClassAbilities.Valid(right)) { return; }
        Span<CombatAbility> quick = stackalloc CombatAbility[SkillBindingProtocol.Slots];
        for (int i = 0; i < quick.Length; i++) { quick[i] = (CombatAbility)reader.ReadUInt8(); if (!SkillBindingProtocol.ValidQuick(quick[i])) { return; } }
        bool changed = !Ready || Class != id || Left != left || Right != right || !available.SequenceEqual(_available);
        for (int i = 0; i < quick.Length; i++) { changed |= _quick[i] != quick[i]; _quick[i] = quick[i]; }
        Class = id; Left = left; Right = right; available.CopyTo(_available); Ready = true;
        ushort lowMana = version != SkillBindingProtocol.LegacyVersion ? reader.ReadUInt16BE() : (ushort)0;
        NecromancerSummonCounts? summons = null;
        DruidSummonCounts? druidSummons = null;
        WarlockSummonCounts? warlockSummons = null;
        if (version == SkillBindingProtocol.SummonStateVersion)
        {
            byte first = reader.ReadUInt8(), second = reader.ReadUInt8(), third = reader.ReadUInt8();
            if (id == DiabloClass.Necromancer)
                summons = new(first, second, third);
            else if (id == DiabloClass.Druid)
                druidSummons = new(first, second, third);
        }
        else if (version == SkillBindingProtocol.ExtendedSummonStateVersion)
        {
            byte first = reader.ReadUInt8(), second = reader.ReadUInt8(), third = reader.ReadUInt8(), fourth = reader.ReadUInt8();
            if (id == DiabloClass.Warlock)
                warlockSummons = new(first, second, third, fourth);
            else if (id == DiabloClass.Druid)
                druidSummons = new(first, second, third, fourth);
            else if (id == DiabloClass.Necromancer)
            {
                var golem = (CombatAbility)fourth;
                if (golem is CombatAbility.None or CombatAbility.ClayGolem or CombatAbility.BloodGolem or CombatAbility.IronGolem or CombatAbility.FireGolem)
                    summons = new(first, second, third, golem);
            }
        }
        if (changed || lowMana != _lowMana || summons != Summons || druidSummons != DruidSummons || warlockSummons != WarlockSummons)
        {
            _lowMana = lowMana;
            Summons = summons;
            DruidSummons = druidSummons;
            WarlockSummons = warlockSummons;
            UIManager.GetGump<ClassSkillBarGump>()?.RequestUpdateContents();
        }
        if (changed)
            UIManager.GetGump<ClassSkillsPanelGump>()?.RequestUpdateContents();
    }
}
