// SPDX-License-Identifier: BSD-2-Clause
using ClassicUO.IO;
using ClassicUO.Network;
using Sanctuary;

namespace ClassicUO.Game;

internal static class ClassStatsClient
{
    private static int[] _values = new int[StatProtocol.Values];
    private static uint _sequence, _nextPoll;
    public static bool Ready { get; private set; }
    private static readonly int[] _caps = [75, 75, 75, 75];
    public static int ResistanceCap(int element) => _caps[element];
    public static string LastMonster { get; private set; }
    public static int ChanceToHit { get; private set; }
    public static int ChanceToBeHit { get; private set; }
    public static uint LevelUpUntil { get; private set; }
    public static (uint Total, uint Start, uint Next)? Experience { get; private set; }

    public static void ReceiveExperience(World world, ref StackDataReader reader)
    {
        if (world.InGame && reader.Remaining == StatProtocol.ExperiencePacketLength - 5
            && reader.ReadUInt8() == StatProtocol.Version)
            Experience = (reader.ReadUInt32BE(), reader.ReadUInt32BE(), reader.ReadUInt32BE());
    }
    public static int Get(StatField field) => _values[(int)field];
    public static int MovementDelay(bool run, bool dead, int delay)
    {
        int penalty = ClassCombatClient.Enabled && Ready && run && !dead ? Get(StatField.RunPenalty) : 0;
        int bonus = ClassCombatClient.Enabled && Ready && run && !dead ? Get(StatField.RunBonus) : 0;
        return (delay * 100 + 99 + bonus - penalty) / (100 + bonus - penalty);
    }
    public static void Reset()
    {
        Ready = false;
        Experience = null;
        LastMonster = null;
        ChanceToHit = ChanceToBeHit = 0;
        System.Array.Fill(_caps, 75);
        LevelUpUntil = 0;
        _sequence = 0;
        _nextPoll = Time.Ticks;
        _values = new int[StatProtocol.Values];
    }
    public static void Update()
    {
        if (ClassCombatClient.Enabled && unchecked((int)(Time.Ticks - _nextPoll)) >= 0)
        {
            _nextPoll = Time.Ticks + StatProtocol.PollMs;
            Send(0);
        }
    }
    public static void Spend(CharacterStat stat)
    {
        if (Ready && Get(StatField.Points) > 0 && (byte)stat <= 3)
        {
            Send((byte)((byte)stat + 1));
        }
    }
    public static void Receive(World world, ref StackDataReader reader)
    {
        const int baseline = 1 + StatProtocol.Values * 4;
        const int extension = StatProtocol.MatchupFields * 4;
        int length = reader.Remaining;
        if (!world.InGame || length < baseline || length > baseline + extension + StatProtocol.MatchupNameBytes)
        {
            return;
        }
        byte version = reader.ReadUInt8();
        if (!(version == StatProtocol.Version && length >= baseline + extension
            || version == StatProtocol.LegacyVersion && length == baseline))
        {
            return;
        }
        var values = new int[StatProtocol.Values];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = reader.ReadInt32BE();
            if (values[i] < 0 && i != (int)StatField.Defense)
            {
                return;
            }
        }
        if (!DiabloClasses.TryFromWire(values[(int)StatField.Class], out _)
            || values[(int)StatField.Level] is < 1 or > 99 || values[(int)StatField.Points] > 490
            || values[(int)StatField.TalentPoints] > 98 || values[(int)StatField.RunPenalty] > 20
            || values[(int)StatField.RunBonus] > 150 || values[(int)StatField.FoodLight] > 3)
        {
            return;
        }
        if (version == StatProtocol.Version)
        {
            System.Span<int> caps = stackalloc int[_caps.Length];
            for (int i = 0; i < caps.Length; i++)
            {
                caps[i] = reader.ReadInt32BE();
                if (caps[i] is < 0 or > 95)
                    return;
            }
            int attack = reader.ReadInt32BE(), defense = reader.ReadInt32BE();
            if (attack is < 0 or > 100 || defense is < 0 or > 100)
                return;
            caps.CopyTo(_caps);
            ChanceToHit = attack;
            ChanceToBeHit = defense;
            LastMonster = reader.Remaining > 0 ? reader.ReadUTF8(reader.Remaining) : null;
        }
        if (Ready && values[(int)StatField.Level] > Get(StatField.Level))
        {
            LevelUpUntil = Time.Ticks + 8000;
        }
        _values = values;
        Ready = true;
    }
    public static void RequestTradeSkills() => Send(StatProtocol.TradeSkillsRequest);

    private static void Send(byte request)
    {
        var writer = new StackDataWriter(11);
        writer.WriteUInt8(0xBF);
        writer.WriteUInt16BE(11);
        writer.WriteUInt16BE(StatProtocol.SubCommand);
        writer.WriteUInt8(StatProtocol.Version);
        writer.WriteUInt8(request);
        writer.WriteUInt32BE(++_sequence);
        NetClient.Socket.Send(writer.BufferWritten);
        writer.Dispose();
    }
}
