// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Assets;
using ClassicUO.Network;
using ClassicUO.Resources;

namespace ClassicUO.Game.UI.Gumps
{
    internal class PartyGump : Gump
    {
        private readonly Label[] _rosterNames;

        public PartyGump(World world, int x, int y, bool canloot) : base(world, 0, 0)
        {
            _rosterNames = new Label[world.Party.Members.Length];
            X = x;
            Y = y;
            CanLoot = canloot;

            CanMove = true;
            AcceptMouseInput = true;
            CanCloseWithRightClick = true;

            BuildGump();
            if (ClassCombatClient.Enabled)
            {
                X = Math.Max(0, (Client.Game.ClientBounds.Width - Width) / 2);
                Y = Math.Max(26, (Client.Game.ClientBounds.Height - Height) / 2);
            }
        }

        public bool CanLoot;


        protected override void UpdateContents()
        {
            Clear();
            BuildGump();
        }

        public override void Update()
        {
            base.Update();

            // A roster packet can arrive before the client has resolved the members' names.
            for (int i = 0; i < _rosterNames.Length; i++)
            {
                if (_rosterNames[i] is { IsDisposed: false } label)
                {
                    string name = World.Party.Members[i]?.Name ?? "…";
                    if (label.Text != name)
                        label.Text = name;
                }
            }
        }

        private void BuildBronzeGump()
        {
            Array.Clear(_rosterNames);
            const int width = 520;
            var party = World.Party;
            bool inParty = party.Leader != 0;
            bool leader = party.Leader == World.Player.Serial;
            int members = 0;
            foreach (var member in party.Members)
                if (member != null && member.Serial != 0)
                    members++;

            Width = width;
            Height = inParty ? Math.Max(226, 76 + 24 * members + 98) : 192;
            WantUpdateSize = false;
            Y = Math.Clamp(Y, 0, Math.Max(0, Client.Game.ClientBounds.Height - Height));
            Add(new SanctuaryBackdrop("character-frame", Width, Height));
            Add(new Label("Party", true, 0x0481, font: 0) { X = 26, Y = 10 });

            void Button(int x, int y, int w, string caption, int action, bool primary = false) =>
                Add(new SanctuarySheetButton(x, y, w, caption, () => OnButtonClick(action), primary));

            if (!inParty)
            {
                Add(new Label(ResGumps.YouAreNotInAParty, true, 0x0481, font: 1) { X = 26, Y = 63 });
                Button(26, 138, 124, "Invite member", (int)Buttons.Add, true);
                Button(420, 138, 74, "Close", (int)Buttons.Cancel);
                return;
            }

            Add(new Label("Members", true, 0x0035, font: 1) { X = 26, Y = 61 });
            int y = 81;
            for (int i = 0; i < party.Members.Length; i++)
            {
                var member = party.Members[i];
                if (member == null || member.Serial == 0)
                    continue;

                Add(new Line(24, y + 22, 470, 1, 0xFF253049) { AcceptMouseInput = false });
                _rosterNames[i] = Add(new Label(member.Name ?? "…", true, 0x0481, maxwidth: 237, font: 1,
                    style: FontStyle.CropTexture) { X = 26, Y = y + 3 });
                if (member.Serial == party.Leader)
                    Add(new Label("Leader", true, 0x0035, font: 1) { X = 265, Y = y + 3 });
                if (member.Serial != World.Player.Serial)
                {
                    Button(354, y - 2, 64, "Tell", (int)Buttons.TellMember + i);
                    if (leader)
                        Button(422, y - 2, 72, "Kick", (int)Buttons.KickMember + i);
                }
                y += 24;
            }

            int actions = Height - 74;
            Button(26, actions, 132, "Party message", (int)Buttons.SendMessage);
            if (leader)
                Button(166, actions, 124, "Invite member", (int)Buttons.Add);
            Button(362, actions, 132, leader ? "Disband party" : "Leave party", (int)Buttons.Leave);

            Button(26, actions + 34, 205, CanLoot ? "Party can loot me" : "Party cannot loot me", (int)Buttons.LootType);
            Button(344, actions + 34, 72, "Cancel", (int)Buttons.Cancel);
            Button(422, actions + 34, 72, "Apply", (int)Buttons.OK, true);
        }

        private void BuildGump()
        {
            if (ClassCombatClient.Enabled)
            {
                BuildBronzeGump();
                return;
            }

            Add
            (
                new ResizePic(0x0A28)
                {
                    Width = 450,
                    Height = 480
                }
            );

            Add
            (
                new Label(ResGumps.Tell, false, 0x0386, font: 1)
                {
                    X = 40,
                    Y = 30
                }
            );

            Add
            (
                new Label(ResGumps.Kick, false, 0x0386, font: 1)
                {
                    X = 80,
                    Y = 30
                }
            );

            Add
            (
                new Label(ResGumps.PartyManifest, false, 0x0386, font: 2)
                {
                    X = 153,
                    Y = 20
                }
            );

            bool isLeader = World.Party.Leader == 0 || World.Party.Leader == World.Player;
            bool isMemeber = World.Party.Leader != 0 && World.Party.Leader != World.Player;

            int yPtr = 48;

            for (int i = 0; i < 10; i++)
            {
                Add
                (
                    new Button((int) (Buttons.TellMember + i), 0x0FAB, 0x0FAD, 0x0FAC)
                    {
                        X = 40,
                        Y = yPtr + 2,
                        ButtonAction = ButtonAction.Activate
                    }
                );

                if (isLeader)
                {
                    Add
                    (
                        new Button((int) (Buttons.KickMember + i), 0x0FB1, 0x0FB3, 0x0FB2)
                        {
                            X = 80,
                            Y = yPtr + 2,
                            ButtonAction = ButtonAction.Activate
                        }
                    );
                }

                Add(new GumpPic(130, yPtr, 0x0475, 0));

                string name = "";

                if (World.Party.Members[i] != null && World.Party.Members[i].Name != null)
                {
                    name = World.Party.Members[i].Name;
                }

                Add
                (
                    new Label
                    (
                        name,
                        false,
                        0x0386,
                        font: 2,
                        maxwidth: 250,
                        align: TEXT_ALIGN_TYPE.TS_CENTER
                    )
                    {
                        X = 140,
                        Y = yPtr + 1
                    }
                );

                yPtr += 25;
            }

            Add
            (
                new Button((int) Buttons.SendMessage, 0x0FAB, 0x0FAD, 0x0FAC)
                {
                    X = 70,
                    Y = 307,
                    ButtonAction = ButtonAction.Activate
                }
            );

            Add
            (
                new Label(ResGumps.SendThePartyAMessage, false, 0x0386, font: 2)
                {
                    X = 110,
                    Y = 307
                }
            );

            if (CanLoot)
            {
                Add
                (
                    new Button((int) Buttons.LootType, 0x0FA2, 0x0FA2, 0x0FA2)
                    {
                        X = 70,
                        Y = 334,
                        ButtonAction = ButtonAction.Activate
                    }
                );

                Add
                (
                    new Label(ResGumps.PartyCanLootMe, false, 0x0386, font: 2)
                    {
                        X = 110,
                        Y = 334
                    }
                );
            }
            else
            {
                Add
                (
                    new Button((int) Buttons.LootType, 0x0FA9, 0x0FA9, 0x0FA9)
                    {
                        X = 70,
                        Y = 334,
                        ButtonAction = ButtonAction.Activate
                    }
                );

                Add
                (
                    new Label(ResGumps.PartyCannotLootMe, false, 0x0386, font: 2)
                    {
                        X = 110,
                        Y = 334
                    }
                );
            }


            Add
            (
                new Button((int) Buttons.Leave, 0x0FAE, 0x0FB0, 0x0FAF)
                {
                    X = 70,
                    Y = 360,
                    ButtonAction = ButtonAction.Activate
                }
            );

            if (isMemeber)
            {
                Add
                (
                    new Label(ResGumps.LeaveTheParty, false, 0x0386, font: 2)
                    {
                        X = 110,
                        Y = 360
                    }
                );
            }
            else
            {
                Add
                (
                    new Label(ResGumps.DisbandTheParty, false, 0x0386, font: 2)
                    {
                        X = 110,
                        Y = 360
                    }
                );
            }

            if (isLeader)
            {
                Add
                (
                    new Button((int) Buttons.Add, 0x0FA8, 0x0FAA, 0x0FA9)
                    {
                        X = 70,
                        Y = 385,
                        ButtonAction = ButtonAction.Activate
                    }
                );

                Add
                (
                    new Label(ResGumps.AddNewMember, false, 0x0386, font: 2)
                    {
                        X = 110,
                        Y = 385
                    }
                );
            }

            Add
            (
                new Button((int) Buttons.OK, 0x00F9, 0x00F8, 0x00F7)
                {
                    X = 130,
                    Y = 430,
                    ButtonAction = ButtonAction.Activate
                }
            );

            Add
            (
                new Button((int) Buttons.Cancel, 0x00F3, 0x00F1, 0x00F2)
                {
                    X = 236,
                    Y = 430,
                    ButtonAction = ButtonAction.Activate
                }
            );
        }

        public override void OnButtonClick(int buttonID)
        {
            switch ((Buttons) buttonID)
            {
                case Buttons.OK:
                    if (World.Party.Leader != 0 && World.Party.CanLoot != CanLoot)
                    {
                        World.Party.CanLoot = CanLoot;
                        NetClient.Socket.Send_PartyChangeLootTypeRequest(CanLoot);
                    }

                    Dispose();

                    break;

                case Buttons.Cancel:
                    Dispose();

                    break;

                case Buttons.SendMessage:
                    if (World.Party.Leader == 0)
                    {
                        GameActions.Print
                        (
                            World,
                            ResGumps.YouAreNotInAParty,
                            0,
                            MessageType.System,
                            3,
                            false
                        );
                    }
                    else
                    {
                        UIManager.SystemChat.TextBoxControl.SetText("/");
                    }

                    break;

                case Buttons.LootType:
                    CanLoot = !CanLoot;
                    RequestUpdateContents();

                    break;

                case Buttons.Leave:
                    if (World.Party.Leader == 0)
                    {
                        GameActions.Print
                        (
                            World,
                            ResGumps.YouAreNotInAParty,
                            0,
                            MessageType.System,
                            3,
                            false
                        );
                    }
                    else
                    {
                        // NetClient.Socket.Send(new PPartyRemoveRequest(World.Player));
                        GameActions.RequestPartyQuit(World.Player);
                        //for (int i = 0; i < 10; i++)
                        //{
                        //    if (World.Party.Members[i] != null && World.Party.Members[i].Serial != 0)
                        //    {
                        //        NetClient.Socket.Send(new PPartyRemoveRequest(World.Party.Members[i].Serial));
                        //    }
                        //}
                    }

                    break;

                case Buttons.Add:
                    if (World.Party.Leader == 0 || World.Party.Leader == World.Player)
                    {
                        NetClient.Socket.Send_PartyInviteRequest();
                    }

                    break;

                default:
                    if (buttonID >= (int) Buttons.TellMember && buttonID < (int) Buttons.KickMember)
                    {
                        int index = (int) (buttonID - Buttons.TellMember);

                        if (World.Party.Members[index] == null || World.Party.Members[index].Serial == 0)
                        {
                            GameActions.Print
                            (
                                World,
                                ResGumps.ThereIsNoOneInThatPartySlot,
                                0,
                                MessageType.System,
                                3,
                                false
                            );
                        }
                        else
                        {
                            //UIManager.SystemChat.textBox.SetText($"/{index + 1}");
                            //UIManager.SystemChat.Mode = ChatMode.Party;
                            UIManager.SystemChat.TextBoxControl.SetText($"/{index + 1} ");
                        }
                    }
                    else if (buttonID >= (int) Buttons.KickMember)
                    {
                        int index = (int) (buttonID - Buttons.KickMember);

                        if (World.Party.Members[index] == null || World.Party.Members[index].Serial == 0)
                        {
                            GameActions.Print
                            (
                                World,
                                ResGumps.ThereIsNoOneInThatPartySlot,
                                0,
                                MessageType.System,
                                3,
                                false
                            );
                        }
                        else
                        {
                            NetClient.Socket.Send_PartyRemoveRequest(World.Party.Members[index].Serial);
                        }
                    }

                    break;
            }
        }

        private enum Buttons
        {
            OK,
            Cancel,
            SendMessage,
            LootType,
            Leave,
            Add,
            TellMember,
            KickMember = TellMember + 10
        }
    }
}