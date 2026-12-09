// SPDX-License-Identifier: BSD-2-Clause

using System.Collections.Generic;
using SDL3;

namespace ClassicUO.Input
{
    internal static class Keyboard
    {
        private static readonly HashSet<SDL.SDL_Keycode> HeldKeys = new();

        public static SDL.SDL_Keymod IgnoreKeyMod { get; } = SDL.SDL_Keymod.SDL_KMOD_CAPS | SDL.SDL_Keymod.SDL_KMOD_NUM | SDL.SDL_Keymod.SDL_KMOD_MODE | SDL.SDL_Keymod.SDL_KMOD_SCROLL;

        public static bool Alt { get; private set; }
        public static bool Shift { get; private set; }
        public static bool Ctrl { get; private set; }


        public static bool IsKeyHeld(SDL.SDL_Keycode key) => key switch
        {
            SDL.SDL_Keycode.SDLK_LALT => Alt,
            SDL.SDL_Keycode.SDLK_LCTRL => Ctrl,
            _ => HeldKeys.Contains(key)
        };

        public static void ClearHeldKeys()
        {
            HeldKeys.Clear();
            Alt = Ctrl = Shift = false;
        }

        //public static bool IsModPressed(SDL.SDL_Keymod mod, SDL.SDL_Keymod tocheck)
        //{
        //    mod ^= mod & IgnoreKeyMod;

        //    return tocheck == mod || mod != SDL.SDL_Keymod.KMOD_NONE && (mod & tocheck) != 0;
        //}

        public static void OnKeyUp(SDL.SDL_KeyboardEvent e)
        {
            HeldKeys.Remove((SDL.SDL_Keycode)e.key);
            SDL.SDL_Keymod mod = e.mod & ~IgnoreKeyMod;

            if ((mod & (SDL.SDL_Keymod.SDL_KMOD_RALT | SDL.SDL_Keymod.SDL_KMOD_LCTRL)) == (SDL.SDL_Keymod.SDL_KMOD_RALT | SDL.SDL_Keymod.SDL_KMOD_LCTRL))
            {
                e.key = (uint)SDL.SDL_Keycode.SDLK_UNKNOWN;
                e.mod = SDL.SDL_Keymod.SDL_KMOD_NONE;
            }

            Shift = (e.mod & SDL.SDL_Keymod.SDL_KMOD_SHIFT) != SDL.SDL_Keymod.SDL_KMOD_NONE;
            Alt = (e.mod & SDL.SDL_Keymod.SDL_KMOD_ALT) != SDL.SDL_Keymod.SDL_KMOD_NONE;
            Ctrl = (e.mod & SDL.SDL_Keymod.SDL_KMOD_CTRL) != SDL.SDL_Keymod.SDL_KMOD_NONE;

        }

        public static void OnKeyDown(SDL.SDL_KeyboardEvent e)
        {
            SDL.SDL_Keymod mod = e.mod & ~IgnoreKeyMod;

            if ((mod & (SDL.SDL_Keymod.SDL_KMOD_RALT | SDL.SDL_Keymod.SDL_KMOD_LCTRL)) == (SDL.SDL_Keymod.SDL_KMOD_RALT | SDL.SDL_Keymod.SDL_KMOD_LCTRL))
            {
                e.key = (uint)SDL.SDL_Keycode.SDLK_UNKNOWN;
                e.mod = SDL.SDL_Keymod.SDL_KMOD_NONE;
            }

            Shift = (e.mod & SDL.SDL_Keymod.SDL_KMOD_SHIFT) != SDL.SDL_Keymod.SDL_KMOD_NONE;
            Alt = (e.mod & SDL.SDL_Keymod.SDL_KMOD_ALT) != SDL.SDL_Keymod.SDL_KMOD_NONE;
            Ctrl = (e.mod & SDL.SDL_Keymod.SDL_KMOD_CTRL) != SDL.SDL_Keymod.SDL_KMOD_NONE;

            if ((SDL.SDL_Keycode)e.key != SDL.SDL_Keycode.SDLK_UNKNOWN)
                HeldKeys.Add((SDL.SDL_Keycode)e.key);
        }
    }
}
