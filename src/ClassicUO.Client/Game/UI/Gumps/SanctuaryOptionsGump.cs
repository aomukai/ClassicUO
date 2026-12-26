// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using SDL3;

namespace ClassicUO.Game.UI.Gumps;

internal sealed class SanctuaryOptionsGump : Gump
{
    private const int Graphics = 1, Sound = 2, Music = 3, Hotkeys = 4, Gameplay = 5;
    private const int PanelWidth = 466, PanelHeight = 375;
    private readonly Profile _profile = ProfileManager.CurrentProfile;
    private readonly SanctuarySheetButton[] _tabs = new SanctuarySheetButton[5];
    private readonly SanctuarySheetButton[] _bindings = new SanctuarySheetButton[SanctuaryMenu.DefaultKeys.Length];
    private static readonly int ForceMoveBinding = SanctuaryMenu.DefaultKeys.Length;
    private readonly SanctuarySheetButton _forceMoveButton;
    private readonly Label _keyHint, _keyHelp;
    private SDL.SDL_Keycode _forceMoveKey;
    private string _keys;
    private int _capturing = -1;

    private bool _borderless, _drawRoofs, _highlightObjects, _transparency;
    private DialogueTypeface _dialogueFont = Settings.GlobalSettings.DialogueFont;
    private bool _sound, _footsteps, _music, _combatMusic, _loginMusic;
    private bool _speech, _backgroundAudio, _autoOpenCorpses, _hideLootedCorpses;
    private bool _classicMidi = Settings.GlobalSettings.SanctuaryClassicMidi;
    private readonly ValueSlider _fps, _speechDelay, _worldZoom, _screenScale, _soundsVolume, _speechVolume, _musicVolume, _loginVolume;

    private SanctuaryOptionsGump(World world, bool hotkeys) : base(world, 0, 0)
    {
        Width = PanelWidth;
        Height = PanelHeight;
        Recenter();
        CanMove = CanCloseWithRightClick = true;
        Add(new SanctuaryBackdrop("character-frame", Width, Height) { CanCloseWithRightClick = true });
        AddText("Options", 24, 16);

        string[] tabs = ["Graphics", "Sound", "Music", "Hotkeys", "Gameplay"];
        for (int i = 0; i < tabs.Length; i++)
        {
            int page = i + 1;
            _tabs[i] = Add(new SanctuarySheetButton(23 + i * 85, 45, 81, tabs[i], () => SelectTab(page)));
        }

        Add(new Line(23, 81, 420, 1, 0xFF486581) { AcceptMouseInput = false });
        Add(new Line(23, 328, 420, 1, 0xFF486581) { AcceptMouseInput = false });
        Add(new SanctuarySheetButton(23, 338, 55, "Help", () => SanctuaryHelpGump.Open(World)));
        Add(new SanctuarySheetButton(166, 338, 73, "Log Out", () => Client.Game.GetScene<GameScene>()?.RequestQuitGame()));
        Add(new SanctuarySheetButton(244, 338, 52, "Quit", GameScene.QuitToDesktop));
        Add(new SanctuarySheetButton(304, 338, 64, "Cancel", Dispose));
        Add(new SanctuarySheetButton(373, 338, 70, "Apply", Apply, primary: true));

        var camera = Client.Game.Scene.Camera;
        AddToggle("Borderless window", Graphics, 0, _profile.WindowBorderless, value => _borderless = value);
        _fps = AddSlider("Frame rate limit", Graphics, 1, Constants.MIN_FPS, Constants.MAX_FPS, Settings.GlobalSettings.FPS, " fps");
        _worldZoom = AddSlider("World zoom", Graphics, 2, (int)Math.Round(100 / camera.ZoomMax),
            (int)Math.Round(100 / camera.ZoomMin), (int)Math.Round(100 / camera.Zoom), "%");
        _screenScale = AddSlider("Interface scale", Graphics, 3, 50, 200, (int)Math.Round(100 * Client.Game.ScreenScale), "%");
        AddToggle("Show roofs", Graphics, 4, _profile.DrawRoofs, value => _drawRoofs = value);
        AddToggle("Highlight objects on hover", Graphics, 5, _profile.HighlightGameObjects, value => _highlightObjects = value);
        AddToggle("Circle of transparency", Graphics, 6, _profile.TransparencyEnabled, value => _transparency = value);
        AddDialogueFonts();

        AddToggle("Sound effects", Sound, 0, _profile.EnableSound, value => _sound = value);
        _soundsVolume = AddSlider("Effects volume", Sound, 1, 0, 100, _profile.SoundVolume, "%");
        AddToggle("Footsteps", Sound, 2, _profile.EnableFootstepsSound, value => _footsteps = value);
        AddToggle(SanctuaryLocalization.Ui("Speech", "Sprachausgabe", "音声"),
            Sound, 3, Settings.GlobalSettings.SanctuarySpeechEnabled, value => _speech = value);
        _speechVolume = AddSlider(SanctuaryLocalization.Ui("Speech volume", "Sprachlautstärke", "音声の音量"),
            Sound, 4, 0, 100, Settings.GlobalSettings.SanctuarySpeechVolume, "%");

        AddToggle("Audio in background", Sound, 5, _profile.ReproduceSoundsInBackground, value => _backgroundAudio = value);
        AddToggle("Open nearby corpses", Gameplay, 0, _profile.AutoOpenCorpses, value => _autoOpenCorpses = value);
        _speechDelay = AddSlider("Overhead text duration", Gameplay, 1, 10, 1000, _profile.SpeechDelay, "%");
        AddToggle("Hide looted corpses", Gameplay, 2, _profile.HideLootedCorpses, value => _hideLootedCorpses = value);

        AddToggle("Game music", Music, 0, _profile.EnableMusic, value => _music = value);
        _musicVolume = AddSlider("Music volume", Music, 1, 0, 100, _profile.MusicVolume, "%");
        AddToggle("Combat music", Music, 2, _profile.EnableCombatMusic, value => _combatMusic = value);
        AddToggle("Login music", Music, 3, Settings.GlobalSettings.LoginMusic, value => _loginMusic = value);
        _loginVolume = AddSlider("Login music volume", Music, 4, 0, 100, Settings.GlobalSettings.LoginMusicVolume, "%");
        int soundtrackY = Row(5, Music);
        AddText("Soundtrack", 30, soundtrackY + 4, Music);
        SanctuarySheetButton modern = null, classic = null;
        void SelectSoundtrack(bool useClassicMidi)
        {
            _classicMidi = useClassicMidi;
            modern.SetPrimary(!useClassicMidi);
            classic.SetPrimary(useClassicMidi);
        }
        modern = Add(new SanctuarySheetButton(225, soundtrackY, 100, "Modern", () => SelectSoundtrack(false), !_classicMidi), Music);
        classic = Add(new SanctuarySheetButton(331, soundtrackY, 106, "Classic MIDI", () => SelectSoundtrack(true), _classicMidi), Music);

        _keys = SanctuaryMenu.GetKeys(_profile);
        _forceMoveKey = SanctuaryMenu.GetForceMoveKey(_profile);
        string[] actions = ["Backpack", "Character", "Journal", "World map", "Class talents", "Skills", "Companion", "Fly / Land (Gargoyle)"];
        for (int i = 0; i < actions.Length; i++)
        {
            int binding = i;
            int y = 93 + i * 24;
            AddText(actions[i], 30, y + 3, Hotkeys);
            _bindings[i] = Add(new SanctuarySheetButton(345, y, 92, "", () =>
            {
                _capturing = binding;
                RefreshBindings("Press a letter. Esc cancels.");
            }, height: 22), Hotkeys);
        }

        AddText("Force Move (hold and click)", 30, 288, Hotkeys);
        _forceMoveButton = Add(new SanctuarySheetButton(345, 285, 92, "", () =>
        {
            _capturing = ForceMoveBinding;
            RefreshBindings("Press Alt, Ctrl, Space, or an unused letter.");
        }, height: 22), Hotkeys);
        _keyHelp = AddText("Esc  Options     Enter  Chat     Tab  Run/Walk", 30, 309, Hotkeys);
        Add(new SanctuarySheetButton(83, 338, 75, "Defaults", () =>
        {
            _keys = SanctuaryMenu.DefaultKeys;
            _forceMoveKey = SanctuaryMenu.DefaultForceMoveKey;
            _capturing = -1;
            RefreshBindings();
        }), Hotkeys);
        _keyHint = AddText("", 30, 309, Hotkeys);
        SelectTab(hotkeys ? Hotkeys : Graphics);
    }

    public bool IsCapturingKey => _capturing >= 0;

    public static void Open(World world, bool hotkeys)
    {
        if (UIManager.GetGump<SanctuaryOptionsGump>() is { } options)
        {
            if (hotkeys)
                options.SelectTab(Hotkeys);
            options.SetInScreen();
            options.BringOnTop();
        }
        else
        {
            UIManager.Add(new SanctuaryOptionsGump(world, hotkeys));
        }
    }

    public void CaptureKey(SDL.SDL_Keycode key, bool modified)
    {
        if (key == SDL.SDL_Keycode.SDLK_ESCAPE)
        {
            _capturing = -1;
            RefreshBindings();
            return;
        }

        if (_capturing == ForceMoveBinding)
        {
            key = key switch
            {
                SDL.SDL_Keycode.SDLK_RALT => SDL.SDL_Keycode.SDLK_LALT,
                SDL.SDL_Keycode.SDLK_RCTRL => SDL.SDL_Keycode.SDLK_LCTRL,
                _ => key
            };
            bool isModifier = key is SDL.SDL_Keycode.SDLK_LALT or SDL.SDL_Keycode.SDLK_LCTRL;
            if ((!isModifier && modified) || !SanctuaryMenu.IsForceMoveKey(key, _keys))
            {
                RefreshBindings("Use Alt, Ctrl, Space, or an unused letter.");
                return;
            }

            _forceMoveKey = key;
            _capturing = -1;
            RefreshBindings();
            return;
        }

        if (modified || key < SDL.SDL_Keycode.SDLK_A || key > SDL.SDL_Keycode.SDLK_Z
            || !SanctuaryMenu.IsMenuLetter((char)key))
        {
            RefreshBindings("Use an unmodified letter. S opens skill bindings.");
            return;
        }

        char letter = (char)key;
        int taken = _keys.IndexOf(letter);
        if (taken >= 0 && taken != _capturing || key == _forceMoveKey)
        {
            RefreshBindings("That letter is assigned to another action.");
            return;
        }

        _keys = _keys[.._capturing] + letter + _keys[(_capturing + 1)..];
        _capturing = -1;
        RefreshBindings();
    }

    private void RefreshBindings(string hint = "")
    {
        for (int i = 0; i < _bindings.Length; i++)
        {
            _bindings[i].SetCaption(i == _capturing ? "Press a key" : char.ToUpperInvariant(_keys[i]).ToString());
            _bindings[i].SetPrimary(i == _capturing);
        }
        _forceMoveButton.SetCaption(_capturing == ForceMoveBinding ? "Press a key" : SanctuaryMenu.ForceMoveKeyName(_forceMoveKey));
        _forceMoveButton.SetPrimary(_capturing == ForceMoveBinding);
        _keyHint.Text = hint;
        _keyHelp.IsVisible = string.IsNullOrEmpty(hint);
    }

    private void SelectTab(int page)
    {
        _capturing = -1;
        RefreshBindings();
        for (int i = 0; i < _tabs.Length; i++)
            _tabs[i].SetPrimary(i + 1 == page);
        ChangePage(page);
    }

    private static int Row(int row, int page = 0) => 93 + row * (page == Graphics ? 28 : 33);

    private Label AddText(string text, int x, int y, int page = 0) =>
        Add(new Label(text, true, 0x0481, font: 1) { X = x, Y = y, AcceptMouseInput = false }, page);

    private void AddToggle(string title, int page, int row, bool value, Action<bool> set)
    {
        int y = Row(row, page);
        AddText(title, 30, y + 4, page);
        SanctuarySheetButton button = null;
        button = Add(new SanctuarySheetButton(345, y, 92, value ? "On" : "Off", () =>
        {
            value = !value;
            set(value);
            button.SetCaption(value ? "On" : "Off");
            button.SetPrimary(value);
        }, value), page);
        set(value);
    }

    private void AddDialogueFonts()
    {
        int y = Row(7, Graphics);
        AddText("Dialogue font", 30, y + 4, Graphics);
        DialogueTypeface[] choices = [DialogueTypeface.Blackletter, DialogueTypeface.Classic, DialogueTypeface.Book];
        var buttons = new SanctuarySheetButton[choices.Length];
        int x = 206;
        for (int i = 0; i < choices.Length; i++)
        {
            var font = choices[i];
            int width = font == DialogueTypeface.Blackletter ? 93 : 63;
            buttons[i] = Add(new SanctuarySheetButton(x, y, width, font.ToString(), () =>
            {
                _dialogueFont = font;
                for (int j = 0; j < buttons.Length; j++)
                    buttons[j].SetPrimary(choices[j] == font);
            }, _dialogueFont == font), Graphics);
            x += width + 6;
        }
    }

    private ValueSlider AddSlider(string title, int page, int row, int min, int max, int value, string suffix)
    {
        int y = Row(row, page);
        AddText(title, 30, y + 4, page);
        return Add(new ValueSlider(203, y, min, max, value, suffix), page);
    }

    private void Recenter()
    {
        X = Math.Max(0, (Client.Game.ClientBounds.Width - Width) / 2);
        Y = Math.Max(0, (Client.Game.ClientBounds.Height - Height) / 2);
    }

    private void Apply()
    {
        var settings = Settings.GlobalSettings;
        var game = Client.Game;

        if (_profile.WindowBorderless != _borderless)
        {
            _profile.WindowBorderless = _borderless;
            game.SetWindowBorderless(_borderless);
        }
        if (_profile.DrawRoofs != _drawRoofs)
        {
            _profile.DrawRoofs = _drawRoofs;
            game.GetScene<GameScene>()?.UpdateMaxDrawZ(true);
        }
        _profile.HighlightGameObjects = _highlightObjects;
        _profile.TransparencyEnabled = _transparency;
        if (_fps.Changed)
            game.SetRefreshRate(_fps.Value);
        if (_worldZoom.Changed)
            _profile.DefaultScale = game.Scene.Camera.Zoom = 100f / _worldZoom.Value;
        if (_screenScale.Changed)
            game.ScreenScale = settings.ScreenScale = _screenScale.Value / 100f;

        _profile.AutoOpenCorpses = _autoOpenCorpses;
        _profile.HideLootedCorpses = _hideLootedCorpses;
        if (_speechDelay.Changed)
        {
            _profile.ScaleSpeechDelay = true;
            _profile.SpeechDelay = _speechDelay.Value;
        }
        _profile.ReproduceSoundsInBackground = _backgroundAudio;

        bool resumeMusic = !_profile.EnableMusic && _music;
        _profile.EnableSound = _sound;
        _profile.SoundVolume = _soundsVolume.Value;
        _profile.EnableFootstepsSound = _footsteps;
        settings.SanctuarySpeechEnabled = _speech;
        settings.SanctuarySpeechVolume = _speechVolume.Value;
        game.Audio.Speech.Update();
        _profile.EnableMusic = _music;
        _profile.MusicVolume = _musicVolume.Value;
        if (_profile.EnableCombatMusic && !_combatMusic && _music)
            resumeMusic = true;
        _profile.EnableCombatMusic = _combatMusic;
        settings.LoginMusic = _loginMusic;
        settings.LoginMusicVolume = _loginVolume.Value;
        bool soundtrackChanged = settings.SanctuaryClassicMidi != _classicMidi;
        settings.SanctuaryClassicMidi = _classicMidi;
        if (settings.DialogueFont != _dialogueFont)
        {
            settings.DialogueFont = _dialogueFont;
            UIManager.GetGump<SanctuaryDialogueGump>()?.RefreshStyle();
        }

        game.Audio.UpdateCurrentSoundsVolume();
        game.Audio.UpdateCurrentMusicVolume();
        if (!_sound)
            game.Audio.StopSounds();
        if (!_music)
            game.Audio.StopMusic();
        else if (resumeMusic)
            game.Audio.StopWarMusic();
        else if (soundtrackChanged)
            game.Audio.RefreshSoundtrack();

        if (_profile.SanctuaryMenuKeys != _keys)
        {
            _profile.SanctuaryMenuKeys = _keys;
            UIManager.GetGump<ClassSkillBarGump>()?.RequestUpdateContents();
        }
        _profile.SanctuaryForceMoveKey = _forceMoveKey;
        UIManager.GetGump<SanctuaryHelpGump>()?.RefreshShortcuts();
        ProfileManager.Save(_profile, ProfileManager.ProfilePath);
        settings.Save();
        Dispose();
    }

    private sealed class ValueSlider : Control
    {
        private const int Track = 165;
        private readonly int _min, _max, _original;
        private readonly Line _fill;
        private readonly Label _caption;
        private readonly string _suffix;
        private bool _dragging;

        public ValueSlider(int x, int y, int min, int max, int value, string suffix)
        {
            X = x;
            Y = y;
            Width = 234;
            Height = 25;
            AcceptMouseInput = true;
            WantUpdateSize = false;
            _min = min;
            _max = max;
            _suffix = suffix;
            Add(new Line(0, 7, Track, 11, 0xFF486581) { AcceptMouseInput = false });
            Add(new Line(1, 8, Track - 2, 9, 0xFF211C22) { AcceptMouseInput = false });
            _fill = Add(new Line(1, 8, 0, 9, 0xFF639AD0) { AcceptMouseInput = false });
            _caption = Add(new Label("", true, 0x0481, font: 1) { Y = 4, AcceptMouseInput = false });
            SetValue(_original = Math.Clamp(value, min, max));
        }

        public int Value { get; private set; }
        public bool Changed => Value != _original;

        public override void Update()
        {
            base.Update();
            if (_dragging && Mouse.LButtonPressed)
                SetFromPosition(Mouse.Position.X - ScreenCoordinateX);
            else
                _dragging = false;
        }

        protected override void OnMouseDown(int x, int y, MouseButtonType button)
        {
            if (button == MouseButtonType.Left && x < Track)
            {
                _dragging = true;
                SetFromPosition(x);
            }
        }

        protected override void OnMouseWheel(MouseEventType delta) =>
            SetValue(Value + (delta == MouseEventType.WheelScrollUp ? 1 : -1));

        private void SetFromPosition(int x) =>
            SetValue(_min + (int)Math.Round((double)x * (_max - _min) / (Track - 1)));

        private void SetValue(int value)
        {
            Value = Math.Clamp(value, _min, _max);
            _fill.Width = (Track - 2) * (Value - _min) / Math.Max(1, _max - _min);
            _caption.Text = Value + _suffix;
            _caption.X = Width - _caption.Width;
        }
    }
}
