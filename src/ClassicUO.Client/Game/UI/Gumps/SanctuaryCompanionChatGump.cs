// SPDX-License-Identifier: BSD-2-Clause
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using SDL3;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps;

internal sealed class SanctuaryCompanionChatGump : Gump
{
    private readonly CompanionChatClient.Context _context;
    private readonly string _name, _session = Guid.NewGuid().ToString("N");
    private readonly string[] _scope;
    private readonly (int X, int Y, int Z, int Map) _origin;
    private readonly bool _travelling;
    private readonly List<CompanionChatClient.Message> _transcript = new();
    private readonly ScrollArea _scroll;
    private readonly ChatInput _input;
    private readonly Label _status;
    private readonly SanctuarySheetButton _send, _cancel;
    private readonly byte _font;
    private readonly int _textWidth;
    private Task<CompanionChatClient.Result> _pending;
    private CancellationTokenSource _cancellation;
    private string _lastSent;
    private int _nextLine;
    private ushort _hits;
    private bool _finished, _followScroll;

    internal bool LocksMovement => !IsDisposed && !_finished;

    internal SanctuaryCompanionChatGump(World world, CompanionChatClient.Context context, string name, ushort portrait)
        : base(world, 0, 0)
    {
        _context = context;
        _name = name;
        _scope = CompanionChatClient.Scope(world, context);
        _origin = (world.Player.X, world.Player.Y, world.Player.Z, world.MapIndex);
        _hits = world.Player.Hits;
        _travelling = world.Player.SanctuaryStoryCompanion == context.Speaker;
        world.Player.Pathfinder.StopAutoWalk();

        var bounds = Client.Game.ClientBounds;
        Width = Math.Clamp(bounds.Width - 16, 320, 750);
        Height = Math.Clamp(bounds.Height - 16, 290, 500);
        X = Math.Max(0, (bounds.Width - Width) / 2);
        Y = Math.Max(0, (bounds.Height - Height) / 2);
        WantUpdateSize = false;
        CanMove = CanCloseWithRightClick = CanCloseWithEsc = true;
        _font = Settings.GlobalSettings.ResolveDialogueFont(Client.Game.UO.FileManager.Fonts);
        int art = Math.Min(148, Width / 4);
        int textX = art + 33;
        int width = Width - textX - 16;
        _textWidth = width - 18;
        Add(new SanctuaryBackdrop("character-frame", Width, Height) { CanCloseWithRightClick = true });
        Add(new SanctuaryPortrait(portrait, 15, 48, art, art));
        Add(new Label(name, true, 0x0481, maxwidth: Width - 30, font: _font, scale: 1.25f) { X = 15, Y = 12 });
        _scroll = Add(new ScrollArea(textX, 46, width, Height - 162, true));
        _status = Add(new Label("", true, 0x0481, maxwidth: width, font: _font)
            { X = textX, Y = Height - 111 });
        Add(new Line(textX, Height - 68, width, 25, 0xFF6C5230) { AcceptMouseInput = false });
        Add(new Line(textX + 1, Height - 67, width - 2, 23, 0xFF201516) { AcceptMouseInput = false });
        _input = Add(new ChatInput(_font, width - 8, Send, Dispose)
            { X = textX + 4, Y = Height - 65, Width = width - 8, Height = 20 });
        _send = Add(new SanctuarySheetButton(textX, Height - 37, Math.Min(82, width / 2),
            Copy("Send", "Senden", "送信"), Send, height: 24, font: _font));
        _cancel = Add(new SanctuarySheetButton(textX + Math.Min(84, width / 2), Height - 37, width - Math.Min(84, width / 2),
            Copy("Cancel reply", "Antwort abbrechen", "応答を取り消す"), CancelReply, height: 24, font: _font));
        _cancel.IsVisible = false;
        Add(new SanctuarySheetButton(13, Height - 37, art, Copy("Farewell", "Leb wohl", "別れを告げる"), Dispose,
            height: 24, font: _font));
        UIManager.KeyboardFocusControl = _input;
        if (CompanionChatClient.TakeMemoryFailure(CompanionChatClient.HistoryKey(_scope, _context)))
            _status.Text = Copy("The last conversation couldn't be remembered.", "Das letzte Gespräch wurde nicht gespeichert.",
                "前の会話は記憶できなかった。");
    }

    internal static string Copy(string en, string de, string ja) =>
        SanctuaryLocalization.Locale switch { "de" => de, "ja" => ja, _ => en };

    private void Send()
    {
        var text = _input.Text.Trim();
        if (_finished || _pending != null || string.IsNullOrWhiteSpace(text))
            return;
        if (Encoding.UTF8.GetByteCount(text) > 2048)
        {
            _status.Text = Copy("Please shorten that message.", "Bitte kürze diese Nachricht.", "メッセージを短くしてください。");
            return;
        }
        _lastSent = text;
        _input.IsEditable = false;
        _cancel.IsVisible = true;
        _status.Text = Copy("Waiting for a reply…", "Warte auf eine Antwort…", "返事を待っています…");
        _cancellation = new CancellationTokenSource();
        _pending = CompanionChatClient.Reply(_context, _scope, _session, _transcript.ToArray(), text, _cancellation.Token);
    }

    private void CancelReply()
    {
        _cancellation?.Cancel();
        EndRequest();
        _status.Text = "";
        if (!IsDisposed && !_finished)
            UIManager.KeyboardFocusControl = _input;
    }

    private void EndRequest()
    {
        _cancellation?.Dispose();
        _cancellation = null;
        _pending = null;
        _cancel.IsVisible = false;
        _input.IsEditable = !_finished;
    }

    private void AddLine(string name, string text)
    {
        var label = _scroll.Add(new Label($"{name}\n{text}", true, 0x0481, maxwidth: _textWidth, font: _font)
            { Y = _nextLine });
        _nextLine += label.Height + 14;
        _followScroll = true;
    }

    public override void Update()
    {
        var player = World.Player;
        if (!World.InGame || player.IsDead || player.InWarMode || ClassCombatClient.AttackGesture || player.Hits < _hits
            || (player.X, player.Y, player.Z, World.MapIndex) != _origin
            || !World.Mobiles.TryGetValue(_context.Speaker, out var target) || target.IsDead
            || Math.Max(Math.Abs(target.X - player.X), Math.Abs(target.Y - player.Y)) > PortraitProtocol.NpcInteractionRange
            || (_travelling && World.Player.SanctuaryStoryCompanion != _context.Speaker))
        {
            Dispose();
            return;
        }
        _hits = player.Hits;
        if (_pending is { IsCompleted: true } pending)
        {
            var result = pending.Status == TaskStatus.RanToCompletion ? pending.Result
                : new CompanionChatClient.Result(Error: "Sanctuary could not complete the AI request.");
            _finished = result.Finished;
            EndRequest();
            _status.Text = result.Error ?? "";
            if (result.Text != null)
            {
                _transcript.Add(new("user", _lastSent));
                _transcript.Add(new("assistant", result.Text));
                AddLine(player.Name ?? "Avatar", _lastSent);
                AddLine(_name, result.Text);
                _input.SetText("");
            }
            if (_finished)
                _send.IsVisible = false;
            else
                UIManager.KeyboardFocusControl = _input;
        }
        base.Update();
        if (_followScroll)
        {
            _scroll.ScrollToEnd();
            _followScroll = false;
        }
    }

    public override void Dispose()
    {
        if (IsDisposed)
            return;
        _cancellation?.Cancel();
        EndRequest();
        if (UIManager.KeyboardFocusControl == _input)
            UIManager.KeyboardFocusControl = null;
        CompanionChatClient.Finish(_context, _scope, _session, _transcript.ToArray());
        base.Dispose();
    }

    private sealed class ChatInput(byte font, int width, Action send, Action close) :
        StbTextBox(font, max_char_count: 512, maxWidth: width, hue: 0x0481)
    {
        protected override void OnKeyDown(SDL.SDL_Keycode key, SDL.SDL_Keymod mod)
        {
            if (key is SDL.SDL_Keycode.SDLK_RETURN or SDL.SDL_Keycode.SDLK_KP_ENTER)
                send();
            else if (key == SDL.SDL_Keycode.SDLK_ESCAPE)
                close();
            else
                base.OnKeyDown(key, mod);
        }
    }
}
