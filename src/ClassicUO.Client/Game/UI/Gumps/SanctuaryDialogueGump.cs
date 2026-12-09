// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps;

internal sealed class SanctuaryDialogueGump : Gump
{
    private bool _waiting, _closedByServer;
    private ushort _portrait;
    private string _name, _line;
    private string[] _topics;
    private CompanionChatClient.Context _liveChat;
    private string _chatStatus;

    public uint Token { get; private set; }

    public SanctuaryDialogueGump(World world) : base(world, 0, 0)
    {
        SizeToViewport();
        X = Math.Max(0, (Client.Game.ClientBounds.Width - Width) / 2);
        Y = Math.Max(0, (Client.Game.ClientBounds.Height - Height) / 2);
        CanMove = CanCloseWithRightClick = true;
        WantUpdateSize = false;
    }

    public void Show(uint token, ushort portrait, string name, string line, string[] topics)
    {
        Client.Game.Audio.Speech.Stop(this);
        Token = token;
        _portrait = portrait;
        _name = name;
        _line = line;
        _topics = topics;
        _liveChat = null;
        _chatStatus = null;
        _waiting = false;
        RefreshStyle();
    }

    internal void OfferChat(CompanionChatClient.Context context)
    {
        _liveChat = context;
        RefreshStyle();
    }

    private void TalkFreely()
    {
        if (_liveChat is not { } context || !World.InGame || World.Player.InWarMode
            || World.Player.IsDead || !World.Mobiles.TryGetValue(context.Speaker, out var target) || target.IsDead)
            return;
        if (CompanionChatClient.Processing(CompanionChatClient.HistoryKey(CompanionChatClient.Scope(World, context), context)))
        {
            _chatStatus = SanctuaryCompanionChatGump.Copy("Give me a moment to think about our last conversation.",
                "Gib mir einen Moment, um über unser letztes Gespräch nachzudenken.", "前の話を考える時間を少しおくれ。");
            RefreshStyle();
            return;
        }
        UIManager.GetGump<SanctuaryCompanionChatGump>()?.Dispose();
        var conversation = new SanctuaryCompanionChatGump(World, context, _name, _portrait);
        CloseFromServer();
        UIManager.Add(conversation);
        conversation.BringOnTop();
    }

    private void SizeToViewport()
    {
        var bounds = Client.Game.ClientBounds;
        Width = Math.Clamp(bounds.Width - 16, 280, 860);
        Height = Math.Clamp(bounds.Height - 16, 224, 440);
        X = Math.Clamp(X, 0, Math.Max(0, bounds.Width - Width));
        Y = Math.Clamp(Y, 0, Math.Max(0, bounds.Height - Height));
    }

    internal void RefreshStyle()
    {
        if (_topics == null)
            return;

        SizeToViewport();
        Clear();
        byte textFont = Settings.GlobalSettings.ResolveDialogueFont(Client.Game.UO.FileManager.Fonts);
        bool customTypeface = textFont != 1;
        byte titleFont = customTypeface ? textFont : (byte)0;
        bool compact = Height < 350 || Width < 540;
        float bodyScale = customTypeface ? 1f : compact ? 1.25f : 1.6f;
        float topicScale = customTypeface ? 1f : compact ? 1f : 1.3f;
        int pad = compact ? 14 : 24, gap = compact ? 12 : 22;
        int artTop = compact ? 49 : 65;
        int artSize = Math.Min(206, Math.Min(Width / 3, Height - artTop - (compact ? 95 : 140)));
        int textX = pad + artSize + gap;
        int textWidth = Width - textX - pad;
        int topicHeight = compact ? 26 : 34;
        int topicTop = Height - pad;
        var replies = new SanctuarySheetButton[_topics.Length];
        for (int i = _topics.Length - 1; i >= 0; i--)
        {
            byte choice = (byte)i;
            var reply = new SanctuarySheetButton(textX, 0, textWidth, _topics[i], () => Choose(choice),
                height: topicHeight, font: textFont, textScale: topicScale, wrapCaption: true);
            topicTop -= reply.Height;
            reply.Y = topicTop;
            replies[i] = reply;
            topicTop -= 6;
        }
        topicTop += 6;
        Add(new SanctuaryBackdrop("character-frame", Width, Height) { CanCloseWithRightClick = true });
        Add(new Line(pad, artTop - 13, Width - pad * 2, 1, 0xFF486581) { AcceptMouseInput = false });
        Add(new Line(pad, artTop, artSize, artSize, 0xFF567B98) { AcceptMouseInput = false });
        Add(new SanctuaryPortrait(_portrait, pad + 2, artTop + 2, artSize - 4, artSize - 4));
        int talkWidth = _liveChat == null ? 0 : Math.Min(152, Width / 3);
        Add(new Label(_name, true, 0x0481, maxwidth: Width - pad * 2 - talkWidth, font: titleFont, scale: compact ? 1f : 1.45f)
            { X = pad, Y = compact ? 9 : 16 });
        if (_liveChat != null)
            Add(new SanctuarySheetButton(Width - pad - talkWidth, compact ? 7 : 12, talkWidth,
                SanctuaryCompanionChatGump.Copy("Let's talk", "Reden wir", "話をしよう"), TalkFreely,
                height: compact ? 24 : 30, font: textFont, textScale: topicScale));
        var scroll = Add(new ScrollArea(textX, artTop, textWidth, Math.Max(18, topicTop - artTop - 16), true));
        scroll.Add(new Label(_chatStatus ?? _line, true, 0x0481, maxwidth: textWidth - 18, font: textFont, scale: bodyScale));
        Add(new Line(textX, topicTop - 9, textWidth, 1, 0xFF486581) { AcceptMouseInput = false });
        if (World.Player is { } player)
        {
            int badgeSize = compact ? 38 : 60;
            int badgeTop = Height - pad - topicHeight - gap - badgeSize;
            Add(new Line(pad, badgeTop, badgeSize, badgeSize, 0xFF567B98) { AcceptMouseInput = false });
            Add(new Line(pad + 2, badgeTop + 2, badgeSize - 4, badgeSize - 4, 0xFF151A21) { AcceptMouseInput = false });
            Add(new SanctuaryPortrait(player, pad + 2, badgeTop + 2, badgeSize - 4, badgeSize - 4));
            int nameWidth = artSize - badgeSize - 8;
            if (nameWidth >= 44)
                Add(new Label(player.Name ?? "", true, 0x0481, maxwidth: nameWidth, font: textFont, scale: topicScale)
                    { X = pad + badgeSize + 8, Y = badgeTop + 10 });
        }
        foreach (var reply in replies)
            Add(reply);
        Add(new SanctuarySheetButton(pad, Height - pad - topicHeight, artSize, "Farewell", Dispose,
            height: topicHeight, font: textFont, textScale: topicScale));
    }

    private void Choose(byte choice)
    {
        if (_waiting)
            return;
        _waiting = true;
        AvatarDialogueClient.Reply(Token, choice);
    }

    public void CloseFromServer()
    {
        _closedByServer = true;
        Dispose();
    }

    public override void Dispose()
    {
        if (!IsDisposed)
            Client.Game.Audio.Speech.Stop(this);
        if (!IsDisposed && !_closedByServer && World.InGame && Token != 0)
            AvatarDialogueClient.Reply(Token, PortraitProtocol.Leave);
        base.Dispose();
    }
}
