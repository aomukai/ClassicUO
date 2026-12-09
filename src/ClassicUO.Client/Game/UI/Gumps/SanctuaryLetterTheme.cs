// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Linq;
using System.Net;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;

namespace ClassicUO.Game.UI.Gumps;

internal static class SanctuaryLetterTheme
{
    // ModernUO's hash of Sanctuary.CoveMessenger+LetterGump.
    private const uint CoveLetter = 0xB7AA038B;
    private const ushort Cream = 0x0481;

    internal static void Apply(Gump gump)
    {
        if (gump.ServerSerial != CoveLetter)
            return;

        var labels = gump.Children.OfType<HtmlControl>().ToArray();
        var title = labels.FirstOrDefault(label => label.Y == 20)?.Text;
        var body = labels.FirstOrDefault(label => label.Y == 60)?.Text;
        var dismiss = labels.FirstOrDefault(label => label.Y == 288 && label.X == 275)?.Text;
        var take = labels.FirstOrDefault(label => label.Y == 288 && label.X == 70)?.Text;
        if (title == null || body == null || dismiss == null)
            return;

        const string id = "cove.jaana.dispatch";
        title = SanctuaryLocalization.Text(id + ".title", Decode(title));
        body = SanctuaryLocalization.Text(id + ".body", Decode(body));
        dismiss = take == null ? SanctuaryLocalization.Ui("Close", "Schließen", "閉じる")
            : SanctuaryLocalization.Ui("Leave", "Gehen", "立ち去る");
        if (take != null)
            take = SanctuaryLocalization.Ui("Take Letter", "Brief nehmen", "手紙を取る");

        var viewport = Client.Game.ClientBounds;
        int width = Math.Clamp(viewport.Width - 16, 280, 488);
        int height = Math.Clamp(viewport.Height - 16, 240, 358);
        int padding = width < 400 ? 20 : 30;
        int buttonY = height - 48;
        byte font = Settings.GlobalSettings.ResolveDialogueFont(Client.Game.UO.FileManager.Fonts);
        bool customTypeface = font != 1;

        gump.Clear();
        gump.Width = width;
        gump.Height = height;
        gump.X = Math.Clamp(gump.X, 0, Math.Max(0, viewport.Width - width));
        gump.Y = Math.Clamp(gump.Y, 0, Math.Max(0, viewport.Height - height));
        gump.Add(new SanctuaryBackdrop("character-frame", width, height, 54) { CanCloseWithRightClick = true });
        gump.Add(new Label(title, true, Cream, maxwidth: width - 2 * padding, font: customTypeface ? font : (byte)0,
            scale: customTypeface ? 1.15f : 1.35f) { X = padding, Y = 16 });

        int textWidth = width - 2 * padding;
        var letter = gump.Add(new ScrollArea(padding, 70, textWidth, buttonY - 82, true));
        letter.Add(new Label(body, true, Cream, maxwidth: textWidth - 18, font: font, scale: customTypeface ? 1f : 1.2f));

        bool narratable = SanctuarySpeech.HasRecording(id + ".body");
        int buttons = 1 + (take != null ? 1 : 0) + (narratable ? 1 : 0);
        int buttonWidth = Math.Min(114, (textWidth - 8 * (buttons - 1)) / buttons);
        gump.Add(new SanctuarySheetButton(padding, buttonY, buttonWidth, dismiss, () => gump.OnButtonClick(0),
            height: 30, font: font));
        if (narratable)
        {
            int playX = take == null ? width - padding - buttonWidth : (width - buttonWidth) / 2;
            gump.Add(new SanctuaryNarrationButton(gump, id + ".body", playX, buttonY, buttonWidth, font));
        }
        if (take != null)
        {
            gump.Add(new SanctuarySheetButton(width - padding - buttonWidth, buttonY, buttonWidth, take,
                () => gump.OnButtonClick(1), primary: true, height: 30, font: font));
        }
    }

    private static string Decode(string text) => WebUtility.HtmlDecode(text
        .Replace("<center>", "", StringComparison.OrdinalIgnoreCase)
        .Replace("</center>", "", StringComparison.OrdinalIgnoreCase)
        .Replace("<br>", "\n", StringComparison.OrdinalIgnoreCase));
}
