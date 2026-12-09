// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Assets;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Utility;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps.CharCreation
{
    internal sealed class CreateCharAppearanceGump : Gump
    {
        private const int Columns = 5, PerPage = Columns * 3;
        private const int PageCount = (AppearanceTemplates.PerGroup + PerPage - 1) / PerPage;
        private readonly CharCreationGump _owner;
        private readonly int[] _selection = new int[AppearanceTemplates.GroupCount];
        private RaceType _race = RaceType.HUMAN;
        private bool _female;
        private int _page;

        public CreateCharAppearanceGump(World world, CharCreationGump owner) : base(world, 0, 0)
        {
            _owner = owner;
            Width = 640;
            Height = 480;
            WantUpdateSize = false;
            Build();
        }

        private int Group => ((int)_race - 1) * 2 + (_female ? 1 : 0);
        internal ushort TemplateId => AppearanceTemplates.IdAt((byte)_race, _female, _selection[Group]);
        internal bool IsFemale => _female;
        internal PortraitLook Appearance => Look(TemplateId);

        private static PortraitLook Look(ushort id)
        {
            if (!AppearanceTemplates.TryGet(id, out var entry))
                throw new ArgumentOutOfRangeException(nameof(id));
            return new((RaceType)entry.Race, entry.Female, 0,
                entry.Skin, entry.Hair, entry.HairHue, entry.Beard, entry.BeardHue, entry.Id);
        }

        private void SelectBody(RaceType race, bool female)
        {
            if (_race == race && _female == female)
                return;
            _race = race;
            _female = female;
            _page = _selection[Group] / PerPage;
            Build();
        }

        private void ShowPage(int page)
        {
            if (page < 0 || page >= PageCount)
                return;
            _page = page;
            Build();
        }

        private void Build()
        {
            Clear();
            CharCreationGump.Frame(this, "Choose thy appearance");
            Text("Race", 53, 103);
            bool elfEnabled = (World.ClientFeatures.Flags & CharacterListFlags.CLF_ELVEN_RACE) != 0
                && World.ClientLockedFeatures.Flags.HasFlag(LockedFeatureFlags.ML);
            bool gargoyleEnabled = Client.Game.UO.Version >= ClientVersion.CV_60144
                && World.ClientLockedFeatures.Flags.HasFlag(LockedFeatureFlags.SA);
            Button(143, 96, 80, "Human", () => SelectBody(RaceType.HUMAN, _female), _race == RaceType.HUMAN);
            if (elfEnabled)
                Button(228, 96, 72, "Elf", () => SelectBody(RaceType.ELF, _female), _race == RaceType.ELF);
            if (gargoyleEnabled)
                Button(305, 96, 79, "Gargoyle", () => SelectBody(RaceType.GARGOYLE, _female), _race == RaceType.GARGOYLE);
            Text("Sex", 53, 141);
            Button(143, 134, 113, "Male", () => SelectBody(_race, false), !_female);
            Button(271, 134, 113, "Female", () => SelectBody(_race, true), _female);

            int offset = _page * PerPage;
            int count = Math.Min(PerPage, AppearanceTemplates.PerGroup - offset);
            for (int i = 0; i < count; i++)
            {
                int index = offset + i;
                var look = Look(AppearanceTemplates.IdAt((byte)_race, _female, index));
                int x = 53 + i % Columns * 66, y = 172 + i / Columns * 64;
                bool selected = _selection[Group] == index;
                Add(new Line(x, y, 61, 60, selected ? 0xFF78BCF5u : 0xFF486581u) { AcceptMouseInput = false });
                Add(new Line(x + 2, y + 2, 57, 56, 0xFF151A21) { AcceptMouseInput = false });
                Add(new SanctuaryPortrait(() => look, x + 2, y + 2, 57, 56));
                var tile = Add(new HitBox(x, y, 61, 60, alpha: 0));
                if (_race == RaceType.GARGOYLE)
                    tile.SetTooltip(HornDescription(look));
                tile.MouseUp += (_, args) =>
                {
                    if (args.Button != MouseButtonType.Left || !tile.MouseIsOver || _selection[Group] == index)
                        return;
                    _selection[Group] = index;
                    Build();
                };
            }

            Button(53, 366, 77, "Previous", () => ShowPage(_page - 1)).IsEnabled = _page > 0;
            Text($"Page {_page + 1} / {PageCount}", 183, 372);
            Button(300, 366, 77, "Next", () => ShowPage(_page + 1)).IsEnabled = _page + 1 < PageCount;

            Add(new Line(406, 98, 186, 186, 0xFF567B98) { AcceptMouseInput = false });
            Add(new Line(408, 100, 182, 182, 0xFF151A21) { AcceptMouseInput = false });
            Add(new SanctuaryPortrait(() => Appearance, 408, 100, 182, 182));
            if (_race == RaceType.GARGOYLE)
                Text(HornDescription(Appearance), 408, 294, 182);
            Button(53, 407, 85, "Back", () => _owner.StepBack());
            Button(486, 407, 106, "Continue", _owner.ShowName, true);
        }

        private static string HornDescription(PortraitLook look)
        {
            var hair = CharacterCreationValues.GetHairComboContent(look.Female, look.Race);
            string title = look.Hair == 0
                ? "Hornless"
                : StyleName(hair, look.Hair);
            if (look.Beard == 0)
                return title;
            var facial = CharacterCreationValues.GetFacialHairComboContent(look.Race);
            string facialStyle = StyleName(facial, look.Beard);
            return title + "\nFacial horns · " + facialStyle;
        }

        private static string StyleName(CharacterCreationValues.ComboContent options, ushort graphic)
        {
            for (int i = 0; i < options.Labels.Length; i++)
                if (options.GetGraphic(i) == graphic)
                    return options.Labels[i];
            return "";
        }

        private SanctuarySheetButton Button(int x, int y, int width, string label, Action action, bool primary = false)
            => Add(new SanctuarySheetButton(x, y, width, label, action, primary));

        private Label Text(string text, int x, int y, int width = 0)
            => Add(new Label(text, true, 0x0481, maxwidth: width, font: 1) { X = x, Y = y, AcceptMouseInput = false });

        internal PlayerMobile CreateCharacter(string name)
        {
            PortraitLook look = Appearance;
            var player = new PlayerMobile(World, 1)
            {
                Name = name, Race = look.Race, IsFemale = look.Female, Graphic = look.Body,
                Hue = look.Skin, Strength = 30, Dexterity = 30, Intelligence = 30
            };
            if (look.Female)
                player.Flags |= Flags.Female;
            AddCreationItem(player, Layer.Hair, look.Hair, look.HairHue);
            AddCreationItem(player, Layer.Beard, look.Beard, look.BeardHue);
            AddCreationItem(player, Layer.Shirt, 0x1518, 0x059F);
            AddCreationItem(player, Layer.Pants, 0x152F, 0x0455);
            return player;
        }

        private void AddCreationItem(PlayerMobile player, Layer layer, ushort graphic, ushort hue)
        {
            if (graphic == 0)
                return;
            Item item = World.GetOrCreateItem(0x4000_0000 + (uint)layer);
            item.Graphic = graphic;
            item.Hue = hue;
            item.Layer = layer;
            item.Container = player;
            player.PushToBack(item);
        }

        public static int Validate(string name)
        {
            return Validate(name, 2, 16, true, false, true, 1, _SpaceDashPeriodQuote, Client.Game.UO.Version >= ClientVersion.CV_5020 ? _Disallowed : new string[] { }, _StartDisallowed);
        }

        public static int Validate(string name, int minLength, int maxLength, bool allowLetters, bool allowDigits, bool noExceptionsAtStart, int maxExceptions, char[] exceptions, string[] disallowed, string[] startDisallowed)
        {
            if (string.IsNullOrEmpty(name) || name.Length < minLength)
                return 3000612;
            else if (name.Length > maxLength)
                return 3000611;
            else if (name.Trim() != name)
                return 3000611;

            int exceptCount = 0;

            name = name.ToLowerInvariant();

            if (!allowLetters || !allowDigits || (exceptions.Length > 0 && (noExceptionsAtStart || maxExceptions < int.MaxValue)))
            {
                for (int i = 0; i < name.Length; ++i)
                {
                    char c = name[i];

                    if (c >= 'a' && c <= 'z')
                    {
                        exceptCount = 0;
                    }
                    else if (c >= '0' && c <= '9')
                    {
                        if (!allowDigits)
                            return 3000611;

                        exceptCount = 0;
                    }
                    else
                    {
                        bool except = false;

                        for (int j = 0; !except && j < exceptions.Length; ++j)
                            if (c == exceptions[j])
                                except = true;

                        if (!except || (i == 0 && noExceptionsAtStart))
                            return 3000611;

                        if (exceptCount++ == maxExceptions)
                            return 3000611;
                    }
                }
            }

            for (int i = 0; i < disallowed.Length; ++i)
            {
                int indexOf = name.IndexOf(disallowed[i]);

                if (indexOf == -1)
                    continue;

                bool badPrefix = (indexOf == 0);

                for (int j = 0; !badPrefix && j < exceptions.Length; ++j)
                    badPrefix = (name[indexOf - 1] == exceptions[j]);

                if (!badPrefix)
                    continue;

                bool badSuffix = ((indexOf + disallowed[i].Length) >= name.Length);

                for (int j = 0; !badSuffix && j < exceptions.Length; ++j)
                    badSuffix = (name[indexOf + disallowed[i].Length] == exceptions[j]);

                if (badSuffix)
                    return 3000611;
            }

            for (int i = 0; i < startDisallowed.Length; ++i)
            {
                if (name.StartsWith(startDisallowed[i]))
                    return 3000611;
            }

            return 0;
        }

        private static readonly char[] _SpaceDashPeriodQuote = new char[]
        {
            ' ', '-', '.', '\''
        };

        private static string[] _StartDisallowed = new string[]
        {
            "seer",
            "counselor",
            "gm",
            "admin",
            "lady",
            "lord"
        };

        private static readonly string[] _Disallowed = new string[]
        {
            "jigaboo",
            "chigaboo",
            "wop",
            "kyke",
            "kike",
            "tit",
            "spic",
            "prick",
            "piss",
            "lezbo",
            "lesbo",
            "felatio",
            "dyke",
            "dildo",
            "chinc",
            "chink",
            "cunnilingus",
            "cum",
            "cocksucker",
            "cock",
            "clitoris",
            "clit",
            "ass",
            "hitler",
            "penis",
            "nigga",
            "nigger",
            "klit",
            "kunt",
            "jiz",
            "jism",
            "jerkoff",
            "jackoff",
            "goddamn",
            "fag",
            "blowjob",
            "bitch",
            "asshole",
            "dick",
            "pussy",
            "snatch",
            "cunt",
            "twat",
            "shit",
            "fuck",
            "tailor",
            "smith",
            "scholar",
            "rogue",
            "novice",
            "neophyte",
            "merchant",
            "medium",
            "master",
            "mage",
            "lb",
            "journeyman",
            "grandmaster",
            "fisherman",
            "expert",
            "chef",
            "carpenter",
            "british",
            "blackthorne",
            "blackthorn",
            "beggar",
            "archer",
            "apprentice",
            "adept",
            "gamemaster",
            "frozen",
            "squelched",
            "invulnerable",
            "osi",
            "origin"
        };

    }
}
