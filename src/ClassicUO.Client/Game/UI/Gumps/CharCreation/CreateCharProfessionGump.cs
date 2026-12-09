// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Game.UI.Controls;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps.CharCreation;

internal sealed class CreateCharProfessionGump : Gump
{
    public CreateCharProfessionGump(World world, CharCreationGump owner, bool female, string name,
        Func<PortraitLook> look) : base(world, 0, 0)
    {
        Width = 640;
        Height = 480;
        WantUpdateSize = false;
        CharCreationGump.Frame(this, "Choose thy first class");
        Add(new Line(442, 100, 150, 150, 0xFF567B98) { AcceptMouseInput = false });
        Add(new SanctuaryPortrait(look, 444, 102, 146, 146));
        Add(new Label(name, true, 0x0481, maxwidth: 148, font: 1) { X = 444, Y = 260, AcceptMouseInput = false });
        var title = Add(new Label("", true, 0x0481, maxwidth: 148, font: 1) { X = 444, Y = 280 });

        DiabloClass[] classes = Enum.GetValues<DiabloClass>();
        SanctuarySheetButton[] buttons = new SanctuarySheetButton[classes.Length];
        DiabloClass? selected = null;
        var enter = new SanctuarySheetButton(486, 396, 106, "Enter World", () =>
        {
            if (selected is { } characterClass)
                owner.EnterWorld(characterClass);
        }, primary: true) { IsEnabled = false, Alpha = 0.5f };

        for (int i = 0; i < classes.Length; i++)
        {
            int index = i;
            var characterClass = classes[index];
            int x = 53 + i % 2 * 184, y = 100 + i / 2 * 67;
            string className = DiabloClasses.DisplayName(characterClass, female);
            buttons[i] = Add(new SanctuarySheetButton(x, y, 168, className, () =>
            {
                selected = characterClass;
                for (int n = 0; n < buttons.Length; n++)
                    buttons[n].SetPrimary(n == index);
                title.Text = $"Level 1 {className}";
                enter.IsEnabled = true;
                enter.Alpha = 1f;
            }));
            Add(new Label(Role(characterClass), true, 0x0481, maxwidth: 168, font: 1)
                { X = x + 4, Y = y + 29, AcceptMouseInput = false });
        }
        Add(new SanctuarySheetButton(53, 396, 85, "Back", () => owner.StepBack()));
        Add(enter);
    }

    private static string Role(DiabloClass characterClass) => characterClass switch
    {
        DiabloClass.Amazon => "Bows and javelins",
        DiabloClass.Sorceress => "Elemental magic",
        DiabloClass.Necromancer => "Summons and curses",
        DiabloClass.Paladin => "Holy combat and auras",
        DiabloClass.Barbarian => "Melee and warcries",
        DiabloClass.Druid => "Nature and shapeshifting",
        DiabloClass.Assassin => "Martial arts and traps",
        DiabloClass.Warlock => "Demons and chaos",
        _ => ""
    };
}
