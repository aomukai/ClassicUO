// SPDX-License-Identifier: BSD-2-Clause

using System.Linq;
using ClassicUO.Game.UI.Controls;

namespace ClassicUO.Game.UI.Gumps;

internal static class SanctuaryResurrectionTheme
{
    // ModernUO's type hashes for the native, Merryn, and shrine resurrection gumps.
    private const uint ResurrectionGump = 0xA0E1F83A;
    private const uint MerrynResurrectionGump = 0xA26A046D;
    private const uint ShrineResurrectionGump = 0x7E62499E;
    private const uint Text = 0xD9F0FFFF;
    private const uint Gold = 0x8AD8FFFF;

    internal static void Apply(Gump gump)
    {
        if (!ClassCombatClient.Enabled || gump.ServerSerial is not (ResurrectionGump or MerrynResurrectionGump or ShrineResurrectionGump))
            return;

        // Match the free offer. Paid resurrection has its own radio buttons and layout.
        var controls = gump.Children.ToArray();
        var background = controls.OfType<ResizePic>().FirstOrDefault(pic => pic.Graphic == 2600
            && pic.X == 0 && pic.Y == 0 && pic.Width == 400);
        if (background == null)
            return;

        Replace(gump, background, new SanctuaryBackdrop("character-frame", 400, 278)
            { CanCloseWithRightClick = true });

        var captions = controls.OfType<HtmlControl>().Where(html => html.Y == 230).ToArray();
        foreach (var control in controls)
        {
            if (control is HtmlControl html && html.Y != 230)
            {
                html.ApplySanctuaryColors(html.Y == 20 ? Gold : Text, hideUnusedScrollbar: true);
            }
            else if (control is Button { ButtonID: 0 or 1 } button)
            {
                int id = button.ButtonID;
                bool accept = id == 1;
                string caption = gump.ServerSerial != ResurrectionGump
                    ? captions.FirstOrDefault(label => label.X == (accept ? 100 : 235))?.Text
                    : null;
                caption ??= Client.Game.UO.FileManager.Clilocs.GetString(accept ? 1011011 : 1011012, true);
                Replace(gump, button, new SanctuarySheetButton(accept ? 50 : 206, 220, 144,
                    caption, () => gump.OnButtonClick(id), accept, height: 31));
            }
        }

        foreach (var caption in captions)
            caption.Dispose();
    }

    private static void Replace(Gump gump, Control original, Control replacement)
    {
        gump.Insert(gump.Children.IndexOf(original), replacement);
        replacement.Page = original.Page;
        original.Dispose();
    }
}
