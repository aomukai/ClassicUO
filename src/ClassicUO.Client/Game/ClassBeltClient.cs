// SPDX-License-Identifier: BSD-2-Clause
using System;
using ClassicUO.Game.Managers;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.IO;
using ClassicUO.Network;
using Sanctuary;

namespace ClassicUO.Game;

internal static class ClassBeltClient
{
    internal readonly record struct Cell(uint Serial, RestorationKind Kind, byte Tier, ushort Graphic, ushort Hue);
    private static Cell[] _cells = new Cell[BeltProtocol.Cells];
    private static uint _sequence, _nextPoll;
    public static int Rows { get; private set; } = 1;
    public static bool Ready { get; private set; }
    public static bool Alive { get; private set; }
    public static bool Expanded { get; private set; }
    public static Cell Get(int cell) => _cells[cell];
    public static bool Overflow
    {
        get
        {
            for (int i = Rows * 4; i < _cells.Length; i++)
            {
                if (_cells[i].Serial != 0) { return true; }
            }
            return false;
        }
    }
    public static void Reset()
    {
        Array.Clear(_cells);
        Rows = 1;
        Ready = Alive = Expanded = false;
        _sequence = 0;
        _nextPoll = Time.Ticks;
    }
    public static void Update()
    {
        if (!ClassCombatClient.Enabled) { return; }
        if (unchecked((int)(Time.Ticks - _nextPoll)) >= 0)
        {
            _nextPoll = Time.Ticks + BeltProtocol.PollMs;
            Send(BeltRequest.Poll);
        }
    }
    public static void Toggle()
    {
        Expanded = !Expanded;
        UIManager.GetGump<ClassSkillBarGump>()?.RequestUpdateContents();
    }
    public static void Send(BeltRequest request, int cell = 0)
    {
        if (!ClassCombatClient.Enabled || cell < 0 || cell >= BeltProtocol.Cells) { return; }
        int length = request == BeltRequest.Use ? BeltProtocol.UseRequestLength : BeltProtocol.RequestLength;
        var writer = new StackDataWriter(length);
        writer.WriteUInt8(0xBF);
        writer.WriteUInt16BE((ushort)length);
        writer.WriteUInt16BE(BeltProtocol.SubCommand);
        writer.WriteUInt8(BeltProtocol.Version);
        writer.WriteUInt8((byte)request);
        writer.WriteUInt8((byte)cell);
        writer.WriteUInt32BE(++_sequence);
        if (request == BeltRequest.Use)
        {
            bool valid = TryAim(Client.Game.UO.World, out var x, out var y, out var z);
            writer.WriteUInt8((byte)(valid ? 1 : 0));
            writer.WriteUInt16BE(x); writer.WriteUInt16BE(y); writer.WriteUInt8((byte)z);
        }
        NetClient.Socket.Send(writer.BufferWritten);
        writer.Dispose();
    }
    public static bool TryAim(World world, out ushort x, out ushort y, out sbyte z, bool groundFirst = false)
    {
        x = y = 0; z = 0;
        var selected = groundFirst && SelectedObject.Ground is { IsDestroyed: false } ground ? ground : SelectedObject.Object;
        if (!world.InGame || !Client.Game.IsActive || !UIManager.IsMouseOverWorld || world.TargetManager.IsTargeting
            || Client.Game.UO.GameCursor.ItemHold.Enabled || selected is not GameObject { IsDestroyed: false } point) { return false; }
        int height = point.Z;
        if (point is Land land) { height = land.IsStretched ? land.AverageZ : land.Z; }
        else if (point is Static tile && tile.ItemData.IsSurface) { height += tile.ItemData.IsBridge ? tile.ItemData.Height / 2 : tile.ItemData.Height; }
        else if (groundFirst && point is Multi multi && multi.ItemData.IsSurface) { height += multi.ItemData.IsBridge ? multi.ItemData.Height / 2 : multi.ItemData.Height; }
        else if (point is Item item && item.ItemData.IsSurface) { height += item.ItemData.IsBridge ? item.ItemData.Height / 2 : item.ItemData.Height; }
        if (height is < -128 or > 127) { return false; }
        x = point.X; y = point.Y; z = (sbyte)height; return true;
    }
    public static bool UseInventoryScroll(World world, uint serial)
    {
        var item = world.Items.Get(serial);
        if (!ClassCombatClient.Enabled || item == null || item.Graphic is not (BeltProtocol.TeleportGraphic or BeltProtocol.IdentifyGraphic or BeltProtocol.PortalGraphic or BeltProtocol.IdentifyTomeGraphic or BeltProtocol.PortalTomeGraphic) || item.Hue != BeltProtocol.TeleportHue && !(item.Graphic == BeltProtocol.IdentifyGraphic && item.Hue == 0)
            || item.RootContainer != world.Player.Serial || world.TargetManager.IsTargeting || Client.Game.UO.GameCursor.ItemHold.Enabled) { return false; }
        GameActions.DoubleClick(world, serial); return true;
    }
    public static void Receive(World world, ref StackDataReader reader)
    {
        if (!world.InGame || reader.Remaining != BeltProtocol.StateLength - 5 || reader.ReadUInt8() != BeltProtocol.Version) { return; }
        reader.ReadUInt32BE(); // Server acknowledgement; all state below is authoritative.
        int rows = reader.ReadUInt8();
        bool alive = reader.ReadUInt8() != 0;
        if (rows is < 1 or > 4) { return; }
        var cells = new Cell[BeltProtocol.Cells];
        bool changed = !Ready || Rows != rows || Alive != alive;
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i] = new Cell(reader.ReadUInt32BE(), (RestorationKind)reader.ReadUInt8(), reader.ReadUInt8(),
                reader.ReadUInt16BE(), reader.ReadUInt16BE());
            changed |= cells[i] != _cells[i];
        }
        _cells = cells;
        Rows = rows;
        Alive = alive;
        Ready = true;
        if (changed) { UIManager.GetGump<ClassSkillBarGump>()?.RequestUpdateContents(); }
    }
}
