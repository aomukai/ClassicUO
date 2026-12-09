// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using Sanctuary;
using SDL3;

namespace ClassicUO.Game.UI.Gumps.CharCreation;

internal sealed class CharCreationGump : Gump
{
    private const int Appearance = 1, Name = 2, Profession = 3;
    private readonly LoginScene _loginScene;
    private readonly CreateCharAppearanceGump _appearance;
    private readonly StbTextBox _name;
    private readonly Label _nameError;
    private CreateCharProfessionGump _profession;
    private bool _submitted;

    public CharCreationGump(World world, LoginScene scene) : base(world, 0, 0)
    {
        _loginScene = scene;
        Width = 640;
        Height = 480;
        WantUpdateSize = false;
        _appearance = Add(new CreateCharAppearanceGump(world, this), Appearance);
        var page = Add(new Gump(world, 0, 0) { Width = 640, Height = 480, WantUpdateSize = false }, Name);
        Frame(page, "Thy name");
        page.Add(new Line(66, 115, 146, 146, 0xFF567B98) { AcceptMouseInput = false });
        page.Add(new SanctuaryPortrait(() => _appearance.Appearance, 68, 117, 142, 142));
        page.Add(new Label("By what name wouldst thou be known?", true, 0x0481, maxwidth: 338, font: 1)
            { X = 244, Y = 135 });
        page.Add(new Line(244, 177, 316, 34, 0xFF567B98) { AcceptMouseInput = false });
        page.Add(new Line(245, 178, 314, 32, 0xFF231A21) { AcceptMouseInput = false });
        _name = page.Add(new StbTextBox(1, 16, 302, true, hue: 0x0481)
            { X = 251, Y = 184, Width = 302, Height = 21 });
        _name.KeyDown += (_, key) =>
        {
            if (key.Key is SDL.SDL_Keycode.SDLK_RETURN or SDL.SDL_Keycode.SDLK_KP_ENTER)
                ChooseProfession();
        };
        _nameError = page.Add(new Label("", true, 0x0481, maxwidth: 316, font: 1) { X = 244, Y = 224 });
        page.Add(new SanctuarySheetButton(53, 396, 85, "Back", () => StepBack()));
        page.Add(new SanctuarySheetButton(486, 396, 106, "Continue", ChooseProfession, primary: true));
        ChangePage(Appearance);
    }

    internal static void Frame(Gump page, string title)
    {
        page.Add(new SanctuaryBackdrop("character-frame", 598, 416) { X = 21, Y = 32, CanMove = false });
        page.Add(new Label(title, true, 0x0481, font: 0) { X = 53, Y = 47, AcceptMouseInput = false });
        page.Add(new Line(53, 79, 539, 1, 0xFF486581) { AcceptMouseInput = false });
    }

    internal void ShowName()
    {
        ChangePage(Name);
        _nameError.Text = "";
        UIManager.KeyboardFocusControl = _name;
    }

    private void ChooseProfession()
    {
        if (ActivePage != Name)
            return;
        int error = CreateCharAppearanceGump.Validate(_name.Text);
        if (error != 0)
        {
            _nameError.Text = Client.Game.UO.FileManager.Clilocs.GetString(error);
            return;
        }

        _profession?.Dispose();
        _profession = Add(new CreateCharProfessionGump(World, this, _appearance.IsFemale, _name.Text.Trim(),
            () => _appearance.Appearance), Profession);
        UIManager.KeyboardFocusControl = null;
        ChangePage(Profession);
    }

    internal void EnterWorld(DiabloClass characterClass)
    {
        if (_submitted || ActivePage != Profession || !DiabloClasses.TryFromWire((int)characterClass, out _))
            return;

        _submitted = true;
        var player = _appearance.CreateCharacter(_name.Text.Trim());
        foreach (var skill in player.Skills)
        {
            skill.ValueFixed = 0;
            skill.BaseFixed = 0;
        }
        _loginScene.CreateCharacter(player, 0, (byte)characterClass, _appearance.TemplateId);
    }

    internal void StepBack()
    {
        if (ActivePage == Profession)
            ShowName();
        else if (ActivePage == Name)
        {
            UIManager.KeyboardFocusControl = null;
            ChangePage(Appearance);
        }
        else
            _loginScene.StepBack();
    }
}
