// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Game.Managers;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Data;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.IO;
using ClassicUO.Network;
using Sanctuary;

namespace ClassicUO.Game;

internal static class AvatarDialogueClient
{
    private static Mobile _identifyPlayer;
    private static uint _identifyVendor;

    internal static bool TakeIdentifyShop(Mobile player, uint vendor)
    {
        bool identify = _identifyPlayer == player && _identifyVendor == vendor;
        _identifyPlayer = null;
        _identifyVendor = 0;
        return identify;
    }

    internal static bool IsOwnCompanion(World world, Mobile mobile) =>
        world.Player?.SanctuaryStoryCompanion == mobile.Serial;

    internal static bool IsHedgeGhost(World world, Mobile mobile) =>
        world.MapIndex == 1 && mobile.IsDead
        && (Array.IndexOf(HedgeMazeLayout.Ghosts, ((int)mobile.X, (int)mobile.Y, (int)mobile.Z)) >= 0
            || Array.IndexOf(HedgeMazeLayout.Fowl, ((int)mobile.X, (int)mobile.Y, (int)mobile.Z)) >= 0);

    internal static bool CanInteract(World world, Mobile mobile) =>
        world.Player is { SanctuaryNpcInteraction: true } && mobile != world.Player
        && (IsOwnCompanion(world, mobile) || mobile.IsHuman && IsHedgeGhost(world, mobile)
            || !mobile.IsDead && mobile.NotorietyFlag is NotorietyFlag.Invulnerable or NotorietyFlag.Innocent
                && !ClassCombatClient.Hostile(mobile) && !ClassCombatClient.Ally(mobile));

    internal static void Interact(uint serial)
    {
        using var writer = new StackDataWriter(PortraitProtocol.InteractPacketLength);
        writer.WriteUInt8(0xBF);
        writer.WriteUInt16BE(PortraitProtocol.InteractPacketLength);
        writer.WriteUInt16BE(PortraitProtocol.SubCommand);
        writer.WriteUInt8(PortraitProtocol.Version);
        writer.WriteUInt32BE(serial);
        NetClient.Socket.Send(writer.BufferWritten);
    }

    internal static void RequestShopTab(uint serial, VendorShopTabs tab)
    {
        using var writer = new StackDataWriter(PortraitProtocol.ShopTabPacketLength);
        writer.WriteUInt8(0xBF);
        writer.WriteUInt16BE(PortraitProtocol.ShopTabPacketLength);
        writer.WriteUInt16BE(PortraitProtocol.SubCommand);
        writer.WriteUInt8(PortraitProtocol.Version);
        writer.WriteUInt8(PortraitProtocol.VendorShop);
        writer.WriteUInt8((byte)tab);
        writer.WriteUInt32BE(serial);
        NetClient.Socket.Send(writer.BufferWritten);
    }

    internal static void Receive(World world, ref StackDataReader reader)
    {
        if (!world.InGame || world.Player == null || reader.Remaining < 2
            || reader.ReadUInt8() != PortraitProtocol.Version)
            return;

        byte kind = reader.ReadUInt8();
        if (kind == StatusEffectProtocol.Snapshot)
        {
            ReadStatusEffects(ref reader);
            return;
        }
        if (kind == PortraitProtocol.VendorShop && reader.Remaining >= 8)
        {
            uint vendor = reader.ReadUInt32BE();
            var tab = (VendorShopTabs)reader.ReadUInt8();
            var tabs = (VendorShopTabs)reader.ReadUInt8();
            if (world.Mobiles.Get(vendor) != null && (tab is VendorShopTabs.Buy or VendorShopTabs.Sell)
                && (tabs & tab) != 0 && ReadText(ref reader, out string title) && reader.Remaining == 0)
            {
                var shop = UIManager.GetGump<ShopGump>();
                var bounds = Client.Game.ClientBounds;
                int x = shop is { IsTabbed: true } ? shop.X : Math.Max(0, (bounds.Width - ShopGump.TradeWidth) / 2);
                int y = shop is { IsTabbed: true } ? shop.Y : Math.Max(0, (bounds.Height - ShopGump.TradeHeight) / 2);
                shop?.Dispose();
                UIManager.Add(new ShopGump(world, vendor, tab == VendorShopTabs.Buy, x, y, tabs: tabs, title: title));
            }
            return;
        }
        if (kind == PortraitProtocol.IdentifyShop && reader.Remaining == 4)
        {
            _identifyPlayer = world.Player;
            _identifyVendor = reader.ReadUInt32BE();
            return;
        }
        if (kind == PortraitProtocol.StoryState && reader.Remaining == 5)
        {
            if (reader.ReadUInt8() != 0)
                world.Player.SanctuaryDiscoveries |= StoryDiscoveries.UnexpectedSummons;
            else
                world.Player.SanctuaryDiscoveries &= ~StoryDiscoveries.UnexpectedSummons;
            world.Player.SanctuaryStoryCompanion = reader.ReadUInt32BE();
            world.Player.SanctuaryStoryStateReceived = true;
            UIManager.GetGump<SanctuaryJournalGump>()?.RefreshDiscoveries();
            return;
        }
        if (kind == PortraitProtocol.BritainDiscoveries && reader.Remaining == 1)
        {
            world.Player.SanctuaryDiscoveries = (StoryDiscoveries)(((ulong)world.Player.SanctuaryDiscoveries & ~0xFFUL)
                | reader.ReadUInt8());
            UIManager.GetGump<SanctuaryJournalGump>()?.RefreshDiscoveries();
            return;
        }
        if (kind == PortraitProtocol.MerydwenJournal && reader.Remaining is 10 or 12)
        {
            var stage = (MerydwenStage)reader.ReadUInt8();
            bool paid = reader.ReadUInt8() != 0;
            ulong due = reader.ReadUInt64BE();
            byte scenes = reader.Remaining == 2 ? reader.ReadUInt8() : (byte)0;
            var abandonedFrom = reader.Remaining == 1 ? (MerydwenStage)reader.ReadUInt8() : MerydwenStage.None;
            if (Enum.IsDefined(stage) && Enum.IsDefined(abandonedFrom) && due <= (ulong)DateTimeOffset.MaxValue.ToUnixTimeSeconds())
            {
                world.Player.MerydwenJourney = new MerydwenJournalState(stage, paid, (long)due, scenes, abandonedFrom);
                UIManager.GetGump<SanctuaryJournalGump>()?.RefreshDiscoveries();
            }
            return;
        }
        if (kind == PortraitProtocol.JournalOrder && reader.Remaining is >= 1 and <= StoryJournal.DiscoveryCount + 1)
        {
            var stage = (GrindStage)reader.ReadUInt8();
            var order = new byte[reader.Remaining];
            var seen = new bool[StoryJournal.DiscoveryCount];
            for (int i = 0; i < order.Length; i++)
            {
                byte bit = reader.ReadUInt8();
                if (bit >= seen.Length || seen[bit])
                    return;
                order[i] = bit;
                seen[bit] = true;
            }
            if (Enum.IsDefined(stage))
            {
                world.Player.GrindJourney = stage;
                world.Player.SanctuaryDiscoveryOrder = order;
                UIManager.GetGump<SanctuaryJournalGump>()?.RefreshDiscoveries();
            }
            return;
        }
        if (kind == PortraitProtocol.WorldDiscoveries && reader.Remaining is 2 or 4 or 8)
        {
            ulong known = (ulong)world.Player.SanctuaryDiscoveries;
            world.Player.SanctuaryDiscoveries = (StoryDiscoveries)(reader.Remaining switch
            {
                8 => reader.ReadUInt64BE(),
                4 => (known & ~0xFFFFFFFFUL) | reader.ReadUInt32BE(),
                _ => (known & ~0xFFFFUL) | reader.ReadUInt16BE()
            });
            UIManager.GetGump<SanctuaryJournalGump>()?.RefreshDiscoveries();
            return;
        }
        if (kind == PortraitProtocol.InteractionEnabled && reader.Remaining == 0)
        {
            world.Player.SanctuaryNpcInteraction = true;
            using var writer = new StackDataWriter(AuthoredTextProtocol.ReadyLength);
            writer.WriteUInt8(0xBF);
            writer.WriteUInt16BE(AuthoredTextProtocol.ReadyLength);
            writer.WriteUInt16BE(PortraitProtocol.SubCommand);
            writer.WriteUInt8(PortraitProtocol.Version);
            writer.WriteUInt8(AuthoredTextProtocol.Ready);
            NetClient.Socket.Send(writer.BufferWritten);
            return;
        }
        if (kind is AuthoredTextProtocol.Reading or AuthoredTextProtocol.Observation)
        {
            ReadAuthoredWriting(world, kind, ref reader);
            return;
        }
        if (kind == AuthoredTextProtocol.Bark)
        {
            ReadAuthoredBark(world, ref reader);
            return;
        }
        if (kind == AuthoredTextProtocol.Conversation)
        {
            ReadAuthoredConversation(world, ref reader);
            return;
        }
        if (kind == PortraitProtocol.AvatarFace && reader.Remaining is 1 or 3 or 7)
        {
            byte face = reader.ReadUInt8();
            if (face < PortraitProtocol.FaceCount)
                world.Player.SanctuaryFace = face;
            ushort template = reader.Remaining >= 2 ? reader.ReadUInt16BE() : (ushort)0;
            world.Player.SanctuaryHaircut = reader.Remaining == 4
                ? (reader.ReadUInt16BE(), reader.ReadUInt16BE()) : null;
            world.Player.SanctuaryAppearanceTemplate = AppearanceTemplates.TryGet(template, out _) ? template : (ushort)0;
            return;
        }

        if (reader.Remaining < 4)
            return;
        uint token = reader.ReadUInt32BE();
        var dialogue = UIManager.GetGump<SanctuaryDialogueGump>();
        if (kind == CompanionChatProtocol.Context)
        {
            if (CompanionChatClient.Enabled && dialogue?.Token == token && reader.Remaining >= 6)
            {
                uint speaker = reader.ReadUInt32BE();
                var character = (CompanionChatCharacter)reader.ReadUInt8();
                byte tier = reader.ReadUInt8();
                if (character is >= CompanionChatCharacter.Wolfgang and <= CompanionChatCharacter.Zevior
                    && tier <= 15 && world.Mobiles.Get(speaker) != null
                    && ReadText(ref reader, out string worldId, 32) && Guid.TryParseExact(worldId, "N", out _)
                    && ReadText(ref reader, out string location, CompanionChatProtocol.MaxLocationBytes)
                    && ReadText(ref reader, out string facts, CompanionChatProtocol.MaxFactsBytes)
                    && reader.Remaining == 0)
                    dialogue.OfferChat(new(speaker, character, tier, worldId, location, facts));
            }
            return;
        }
        if (kind == PortraitProtocol.Closed && reader.Remaining == 0)
        {
            if (dialogue?.Token == token)
                dialogue.CloseFromServer();
            return;
        }
        bool extendedPortrait = kind == PortraitProtocol.ExtendedConversation;
        if ((!extendedPortrait && kind != PortraitProtocol.Conversation) || reader.Remaining < (extendedPortrait ? 3 : 2))
            return;
        ushort portrait = extendedPortrait ? reader.ReadUInt16BE() : reader.ReadUInt8();
        int count = reader.ReadUInt8();
        if (!PortraitProtocol.IsNpcPortrait(portrait) || count > PortraitProtocol.MaxReplies
            || !ReadText(ref reader, out string name) || !ReadText(ref reader, out string line))
            return;
        var replies = new string[count];
        for (int i = 0; i < count; i++)
            if (!ReadText(ref reader, out replies[i]))
                return;
        if (reader.Remaining != 0)
            return;

        UIManager.GetGump<SanctuaryCompanionChatGump>()?.Dispose();
        if (dialogue == null)
            UIManager.Add(dialogue = new SanctuaryDialogueGump(world));
        dialogue.Show(token, portrait, name, line, replies);
        dialogue.BringOnTop();
    }

    private static void ReadAuthoredWriting(World world, byte packetKind, ref StackDataReader reader)
    {
        if (reader.Remaining < 2)
            return;
        var kind = (AuthoredTextKind)reader.ReadUInt8();
        var presentation = (SpeechPresentation)reader.ReadUInt8();
        if (!ReadText(ref reader, out string id, AuthoredTextProtocol.MaxIdBytes)
            || !AuthoredTextProtocol.ValidId(id))
            return;

        if (packetKind == AuthoredTextProtocol.Observation)
        {
            if (kind == AuthoredTextKind.Observation && presentation is SpeechPresentation.None or SpeechPresentation.AvatarOverhead
                && ReadText(ref reader, out string text) && reader.Remaining == 0)
            {
                string subtitle = presentation == SpeechPresentation.AvatarOverhead
                    ? SanctuaryLocalization.Text(id, text) : null;
                Client.Game.Audio.PlaySpeech(world, world.Player, id, subtitle);
            }
            return;
        }

        if (kind is not (AuthoredTextKind.Letter or AuthoredTextKind.Book or AuthoredTextKind.Sign)
            || presentation != SpeechPresentation.None
            || !ReadText(ref reader, out string narrationId, AuthoredTextProtocol.MaxIdBytes, allowEmpty: true)
            || narrationId.Length != 0 && !AuthoredTextProtocol.ValidId(narrationId)
            || !ReadText(ref reader, out string title)
            || !ReadText(ref reader, out string author, allowEmpty: true)
            || !ReadText(ref reader, out string body, AuthoredTextProtocol.MaxBodyBytes) || reader.Remaining != 0)
            return;

        UIManager.GetGump<SanctuaryReadingGump>()?.Dispose();
        UIManager.Add(new SanctuaryReadingGump(world,
            SanctuaryLocalization.Text(id + ".title", title), SanctuaryLocalization.Text(id + ".author", author),
            SanctuaryLocalization.Text(id + ".body", body), narrationId));
    }

    private static void ReadAuthoredBark(World world, ref StackDataReader reader)
    {
        if (reader.Remaining < 7)
            return;
        var speaker = world.Mobiles.Get(reader.ReadUInt32BE());
        ushort hue = reader.ReadUInt16BE();
        var kind = (AuthoredTextKind)reader.ReadUInt8();
        if (speaker == null || kind is not (AuthoredTextKind.CombatBark or AuthoredTextKind.Companion)
            || !ReadText(ref reader, out string id, AuthoredTextProtocol.MaxIdBytes)
            || !ReadText(ref reader, out string speakerId, AuthoredTextProtocol.MaxIdBytes)
            || !AuthoredTextProtocol.ValidId(id) || !AuthoredTextProtocol.ValidId(speakerId)
            || !ReadText(ref reader, out string text) || reader.Remaining != 0)
            return;
        speaker.AddMessage(MessageType.Regular, SanctuaryLocalization.Text(id, text), 1, hue, true, TextType.OBJECT);
        if (!Client.Game.Audio.Speech.Busy && SanctuarySpeech.HasRecording(id))
            Client.Game.Audio.PlaySpeech(world, speaker, id);
    }

    private static void ReadAuthoredConversation(World world, ref StackDataReader reader)
    {
        if (reader.Remaining < 8)
            return;

        uint token = reader.ReadUInt32BE();
        ushort portrait = reader.ReadUInt16BE();
        var kind = (AuthoredTextKind)reader.ReadUInt8();
        int count = reader.ReadUInt8();
        if (!PortraitProtocol.IsNpcPortrait(portrait) || count > PortraitProtocol.MaxReplies
            || kind is not (AuthoredTextKind.Dialogue or AuthoredTextKind.Companion)
            || !ReadText(ref reader, out string id, AuthoredTextProtocol.MaxIdBytes)
            || !ReadText(ref reader, out string speakerId, AuthoredTextProtocol.MaxIdBytes)
            || !AuthoredTextProtocol.ValidId(id) || !AuthoredTextProtocol.ValidId(speakerId)
            || !ReadText(ref reader, out string name)
            || !ReadText(ref reader, out string line, AuthoredTextProtocol.MaxBodyBytes))
            return;

        var replies = new string[count];
        for (int i = 0; i < count; i++)
        {
            if (!ReadText(ref reader, out string replyId, AuthoredTextProtocol.MaxIdBytes, allowEmpty: true)
                || !ReadText(ref reader, out string reply))
                return;
            replies[i] = SanctuaryLocalization.Text(replyId, reply);
        }
        if (reader.Remaining != 0)
            return;

        var dialogue = UIManager.GetGump<SanctuaryDialogueGump>();
        UIManager.GetGump<SanctuaryCompanionChatGump>()?.Dispose();
        if (dialogue == null)
            UIManager.Add(dialogue = new SanctuaryDialogueGump(world));
        dialogue.Show(token, portrait, SanctuaryLocalization.Text(speakerId + ".name", name),
            SanctuaryLocalization.Text(id, line), replies);
        dialogue.BringOnTop();
        if (SanctuarySpeech.HasRecording(id))
            Client.Game.Audio.PlaySpeech(world, dialogue, id);
    }

    private static void ReadStatusEffects(ref StackDataReader reader)
    {
        if (UIManager.GetGump<BuffGump>() is not { } gump || reader.Remaining < 7)
            return;
        uint target = reader.ReadUInt32BE();
        if (!ReadText(ref reader, out var targetName, allowEmpty: true) || reader.Remaining < 1)
            return;
        int count = reader.ReadUInt8();
        if (count > StatusEffectProtocol.MaxEntries)
            return;
        var entries = new BuffIcon[count];
        for (int i = 0; i < count; i++)
        {
            if (reader.Remaining < 11)
                return;
            ushort graphic = reader.ReadUInt16BE();
            byte flags = reader.ReadUInt8();
            uint time = reader.ReadUInt32BE();
            if (graphic == 0 || flags > (StatusEffectProtocol.Harmful | StatusEffectProtocol.OnTarget)
                || !ReadText(ref reader, out var title) || !ReadText(ref reader, out var description))
                return;
            bool harmful = (flags & StatusEffectProtocol.Harmful) != 0;
            bool onTarget = (flags & StatusEffectProtocol.OnTarget) != 0;
            string type = harmful
                ? SanctuaryLocalization.Ui("Debuff", "Schwächung", "弱体効果")
                : SanctuaryLocalization.Ui("Buff", "Verstärkung", "強化効果");
            string subject = "";
            if (onTarget)
            {
                subject = "\n" + (targetName.Length == 0 ? SanctuaryLocalization.Ui("Enemy", "Gegner", "敵")
                    : SanctuaryLocalization.Ui($"On {targetName}", $"Auf {targetName}", $"対象 {targetName}"));
            }
            entries[i] = new BuffIcon(graphic, time, $"{title} · {type}{subject}\n{description}", harmful, onTarget);
        }
        if (reader.Remaining == 0)
            gump.ShowSanctuaryEffects(target, entries);
    }

    private static bool ReadText(ref StackDataReader reader, out string text,
        int max = PortraitProtocol.MaxTextBytes, bool allowEmpty = false)
    {
        text = null;
        if (reader.Remaining < 2)
            return false;
        int length = reader.ReadUInt16BE();
        if (length == 0 && !allowEmpty || length > max || reader.Remaining < length)
            return false;
        text = length == 0 ? "" : reader.ReadUTF8(length);
        return true;
    }

    internal static void Reply(uint token, byte choice)
    {
        var writer = new StackDataWriter(PortraitProtocol.ReplyPacketLength);
        writer.WriteUInt8(0xBF);
        writer.WriteUInt16BE(PortraitProtocol.ReplyPacketLength);
        writer.WriteUInt16BE(PortraitProtocol.SubCommand);
        writer.WriteUInt8(PortraitProtocol.Version);
        writer.WriteUInt32BE(token);
        writer.WriteUInt8(choice);
        NetClient.Socket.Send(writer.BufferWritten);
        writer.Dispose();
    }
}
