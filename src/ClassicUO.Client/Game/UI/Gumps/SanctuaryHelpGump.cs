// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;

namespace ClassicUO.Game.UI.Gumps;

internal sealed class SanctuaryHelpGump : Gump
{
    private static readonly string[] WindowNames = ["Backpack", "Character", "Journal", "World map", "Class talents", "Skills", "Companion"];
    private readonly Label _forceMoveLabel;
    private readonly Label[] _windowLabels = new Label[WindowNames.Length];

    private SanctuaryHelpGump(World world) : base(world, 0, 0)
    {
        Width = 466;
        Height = 320;
        X = Math.Max(0, (Client.Game.ClientBounds.Width - Width) / 2);
        Y = Math.Max(0, (Client.Game.ClientBounds.Height - Height) / 2);
        CanMove = CanCloseWithRightClick = true;
        Add(new SanctuaryBackdrop("character-frame", Width, Height) { CanCloseWithRightClick = true });
        Text("Help", 24, 17);
        Text("Windows", 26, 57);
        Text("Combat and interaction", 192, 57);
        Add(new Line(24, 79, 418, 1, 0xFF486581) { AcceptMouseInput = false });

        for (int i = 0; i < _windowLabels.Length; i++)
            _windowLabels[i] = Text("", 26, 96 + i * 20);
        Text("Esc   Options", 26, 232);
        Text("Enter   World chat", 26, 250);

        Text("S   Assign skills", 192, 96);
        Text("F1–F12   Use an assigned skill", 192, 121);
        Text("1–4   Use a potion belt column", 192, 146);
        Text("Tab   Toggle run and walk", 192, 171);
        Text("Click a corpse to view nearby loot.", 192, 196);
        Text("Drag your avatar to show their health.", 192, 221);
        _forceMoveLabel = Text("", 192, 246);
        RefreshShortcuts();

        Add(new Line(24, 262, 418, 1, 0xFF486581) { AcceptMouseInput = false });
        Add(new SanctuarySheetButton(24, 274, 111, "Contact Staff", GameActions.RequestHelp));
        Add(new SanctuarySheetButton(361, 274, 81, "Close", Dispose));
    }

    private Label Text(string text, int x, int y) =>
        Add(new Label(text, true, 0x0481, font: 1) { X = x, Y = y, AcceptMouseInput = false });

    public void RefreshShortcuts()
    {
        var forceMove = SanctuaryMenu.GetForceMoveKey(ProfileManager.CurrentProfile);
        _forceMoveLabel.Text = $"{SanctuaryMenu.ForceMoveKeyName(forceMove)} + click   Force Move";
        for (int i = 0; i < _windowLabels.Length; i++)
            _windowLabels[i].Text = $"{SanctuaryMenu.Shortcut((SanctuaryWindow)i)}   {WindowNames[i]}";
    }

    public static void Open(World world)
    {
        if (UIManager.GetGump<SanctuaryHelpGump>() is { } help)
        {
            help.SetInScreen();
            help.BringOnTop();
        }
        else
        {
            UIManager.Add(new SanctuaryHelpGump(world));
        }
    }
}
