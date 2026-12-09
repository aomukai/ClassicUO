// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Input;
using ClassicUO.Network;
using Sanctuary;
using SDL3;

namespace ClassicUO.Game;

internal enum SanctuaryWindow
{
    Backpack,
    Character,
    Journal,
    WorldMap,
    Talents,
    Skills,
    Companion,
    Options
}

internal static class SanctuaryMenu
{
    internal const string DefaultKeys = "bcjmtkof";
    internal const SDL.SDL_Keycode DefaultForceMoveKey = SDL.SDL_Keycode.SDLK_LALT;
    private const int FlightKeyIndex = 7;

    internal static bool IsMenuLetter(char key) => key is >= 'a' and <= 'z' and not 's';

    internal static string GetKeys(Profile profile)
    {
        string keys = profile.SanctuaryMenuKeys;
        if (keys?.Length is not (4 or 6 or 7 or 8))
            return DefaultKeys;

        for (int i = 0; i < keys.Length; i++)
            if (!IsMenuLetter(keys[i]) || keys.IndexOf(keys[i]) != i)
                return DefaultKeys;

        for (int i = keys.Length; i < DefaultKeys.Length; i++)
        {
            char key = DefaultKeys[i];
            if (keys.Contains(key))
            {
                for (key = 'a'; !IsMenuLetter(key) || keys.Contains(key); key++) { }
            }
            keys += key;
        }
        return keys;
    }

    internal static bool IsForceMoveKey(SDL.SDL_Keycode key, string menuKeys) =>
        key is SDL.SDL_Keycode.SDLK_LALT or SDL.SDL_Keycode.SDLK_LCTRL or SDL.SDL_Keycode.SDLK_SPACE
        || key is >= SDL.SDL_Keycode.SDLK_A and <= SDL.SDL_Keycode.SDLK_Z
            && IsMenuLetter((char)key) && !menuKeys.Contains((char)key);

    internal static SDL.SDL_Keycode GetForceMoveKey(Profile profile) =>
        IsForceMoveKey(profile.SanctuaryForceMoveKey, GetKeys(profile))
            ? profile.SanctuaryForceMoveKey : DefaultForceMoveKey;

    internal static string ForceMoveKeyName(SDL.SDL_Keycode key) => key switch
    {
        SDL.SDL_Keycode.SDLK_LALT => "Alt",
        SDL.SDL_Keycode.SDLK_LCTRL => "Ctrl",
        SDL.SDL_Keycode.SDLK_SPACE => "Space",
        _ => char.ToUpperInvariant((char)key).ToString()
    };

    internal static string Shortcut(SanctuaryWindow window) => window == SanctuaryWindow.Options
        ? "Esc"
        : char.ToUpperInvariant(GetKeys(ProfileManager.CurrentProfile)[(int)window]).ToString();

    internal static bool HandleKey(World world, SDL.SDL_KeyboardEvent e)
    {
        var chat = UIManager.SystemChat;
        var focus = UIManager.KeyboardFocusControl;
        if (!world.InGame || UIManager.IsModalOpen || chat == null || chat.IsActive
            || (focus != null && focus != chat.TextBoxControl))
            return false;

        var key = (SDL.SDL_Keycode)e.key;
        bool escape = key == SDL.SDL_Keycode.SDLK_ESCAPE;
        if (escape && world.TargetManager.IsTargeting)
            return false;

        bool modified = Keyboard.Ctrl || Keyboard.Alt || Keyboard.Shift || (e.mod & SDL.SDL_Keymod.SDL_KMOD_GUI) != 0;
        var options = UIManager.GetGump<SanctuaryOptionsGump>();
        if (options?.IsCapturingKey == true)
        {
            if (!e.repeat)
                options.CaptureKey(key, modified);
            return true;
        }

        if (!ClassCombatClient.Enabled && !escape)
            return false;

        var binding = ProfileManager.CurrentProfile.SanctuaryForceMoveKey;
        if (!modified && key == binding && IsForceMoveKey(binding, GetKeys(ProfileManager.CurrentProfile)))
            return true;

        if (modified)
            return false;

        int menu = key is >= SDL.SDL_Keycode.SDLK_A and <= SDL.SDL_Keycode.SDLK_Z
            ? GetKeys(ProfileManager.CurrentProfile).IndexOf((char)key)
            : -1;
        if (!escape && menu < 0)
            return false;

        if (menu == FlightKeyIndex)
        {
            if (world.Player?.Race != RaceType.GARGOYLE)
                return false;

            if (!e.repeat)
                NetClient.Socket.Send_ToggleGargoyleFlying();
            return true;
        }

        if (!e.repeat)
        {
            if (escape && world.Player.Pathfinder.AutoWalking && world.Player.Pathfinder.PathindingCanBeCancelled)
                world.Player.Pathfinder.StopAutoWalk();
            Toggle(world, escape ? SanctuaryWindow.Options : (SanctuaryWindow)menu);
        }
        return true;
    }

    internal static void Toggle(World world, SanctuaryWindow window)
    {
        switch (window)
        {
            case SanctuaryWindow.Backpack:
                if (world.Player.FindItemByLayer(Layer.Backpack) is { } backpack)
                {
                    if (UIManager.GetGump<ContainerGump>(backpack.Serial) is { } pack)
                        pack.Dispose();
                    else
                        GameActions.OpenBackpack(world);
                }
                break;
            case SanctuaryWindow.Character:
                if (UIManager.GetGump<PaperDollGump>(world.Player.Serial) is { } paperdoll)
                    paperdoll.Dispose();
                else
                    GameActions.OpenPaperdoll(world, world.Player.Serial);
                break;
            case SanctuaryWindow.Companion:
                uint companion = world.Player.SanctuaryStoryCompanion;
                if (companion != 0)
                {
                    if (UIManager.GetGump<PaperDollGump>(companion) is { } sheet)
                        sheet.Dispose();
                    else
                        SanctuaryCharacterStats.RequestCompanion(companion, CompanionStatRequest.OpenSheet);
                }
                break;
            case SanctuaryWindow.Journal:
                if (UIManager.GetGump<SanctuaryJournalGump>() is { } journal)
                    journal.Dispose();
                else
                    SanctuaryJournalGump.Open(world);
                break;
            case SanctuaryWindow.WorldMap:
                if (UIManager.GetGump<WorldMapGump>() is { } map)
                    map.SaveAndClose();
                else
                    GameActions.OpenWorldMap(world);
                break;
            case SanctuaryWindow.Talents:
                foreach (var gump in UIManager.Gumps)
                {
                    if (!gump.IsDisposed && gump.ServerSerial == ClassGumpProtocol.Talents)
                    {
                        gump.Dispose();
                        return;
                    }
                }
                GameActions.Say("[Class");
                break;
            case SanctuaryWindow.Skills:
                if (UIManager.GetGump<SanctuarySkillsGump>() is { } skills)
                    skills.Dispose();
                else
                    SanctuarySkillsGump.Open(world);
                break;
            case SanctuaryWindow.Options:
                if (UIManager.GetGump<SanctuaryOptionsGump>() is { } settings)
                    settings.Dispose();
                else
                    GameActions.OpenSettings(world);
                break;
        }
    }
}
