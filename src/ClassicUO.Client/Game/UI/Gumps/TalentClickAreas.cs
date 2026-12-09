// SPDX-License-Identifier: BSD-2-Clause
using System.Collections.Generic;
using System;
using System.IO;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.Managers;
using ClassicUO.Input;

namespace ClassicUO.Game.UI.Gumps;

internal static class TalentClickAreas
{
    public static void Attach(Gump gump)
    {
        Trace($"attach type={gump.ServerSerial:X8} serial={gump.LocalSerial} position={gump.X},{gump.Y}");
        if (gump.ServerSerial != Sanctuary.ClassGumpProtocol.Talents)
        {
            return;
        }
        // Overlay after parsing so the HTML labels cannot intercept card clicks.
        var buttons = new List<Button>();
        foreach (var child in gump.Children)
        {
            if (child is Button button)
            {
                buttons.Add(button);
            }
        }
        foreach (var button in buttons)
        {
            int id = button.ButtonID;
            HitBox area;
            if (id is >= 100 and < 110)
            {
                area = new HitBox(button.X - 3, button.Y - 28, 114, 46, alpha: 0.12f);
            }
            else if (id is >= 1000 and < 1010)
            {
                area = new HitBox(button.X, button.Y - 3, 188, 30, "Learn this skill for one point", 0.12f);
            }
            else
            {
                continue;
            }
            area.MouseDown += (_, e) =>
            {
                if (e.Button == MouseButtonType.Left)
                {
                    Trace($"submit type={gump.ServerSerial:X8} serial={gump.LocalSerial} button={id}");
                    gump.OnButtonClick(id);
                }
            };
            gump.Add(area, button.Page);
        }
    }

    public static void TraceMouse(string phase)
    {
        Trace($"mouse {phase} at={Mouse.Position} over={UIManager.MouseOverControl?.GetType().Name} root={UIManager.MouseOverControl?.RootParent?.GetType().Name} world={UIManager.IsMouseOverWorld}");
    }

    private static void Trace(string value)
    {
        string folder = Path.Combine(CUOEnviroment.ExecutablePath, "Data", "Client");
        if (!File.Exists(Path.Combine(folder, "talent-input.enabled")))
        {
            return;
        }
        try
        {
            File.AppendAllText(Path.Combine(folder, "talent-input.log"), $"{DateTime.UtcNow:O} {value}\n");
        }
        catch (IOException)
        {
        }
    }
}
