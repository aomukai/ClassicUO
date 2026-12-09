// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Scenes;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Sanctuary;

namespace ClassicUO.Game.UI.Controls;

internal readonly record struct PortraitLook(RaceType Race, bool Female, byte Face, ushort Skin,
    ushort Hair, ushort HairHue, ushort Beard, ushort BeardHue, ushort Template = 0, bool Styled = false)
{
    internal static PortraitLook From(Mobile mobile)
    {
        var hair = mobile.FindItemByLayer(Layer.Hair);
        var beard = mobile.FindItemByLayer(Layer.Beard);
        var haircut = (mobile as PlayerMobile)?.SanctuaryHaircut;
        return new(mobile.Race, mobile.IsFemale, mobile is PlayerMobile player ? player.SanctuaryFace : (byte)0,
            (ushort)(mobile.Hue & 0x3FFF), haircut?.Style ?? hair?.Graphic ?? 0, haircut?.Hue ?? (ushort)((hair?.Hue ?? 0) & 0x3FFF),
            beard?.Graphic ?? 0, (ushort)((beard?.Hue ?? 0) & 0x3FFF),
            mobile is PlayerMobile avatar ? avatar.SanctuaryAppearanceTemplate : (ushort)0, haircut.HasValue);
    }

    internal ushort Body => Race switch
    {
        RaceType.ELF => Female ? (ushort)0x025E : (ushort)0x025D,
        RaceType.GARGOYLE => Female ? (ushort)0x029B : (ushort)0x029A,
        _ => Female ? (ushort)0x0191 : (ushort)0x0190
    };
}

internal sealed class SanctuaryPortrait : Control
{
    private static FaceAtlas[] _faces;
    private static readonly Dictionary<(ushort, int), Texture2D> StylistSheets = new();
    private static Texture2D _wolfgangFace;
    private static Texture2D _merydwenFace;
    private static Texture2D _ayilaFace;
    private static Texture2D _vesperMayorFace;
    private static readonly string[] _covePortraitNames =
        ["portrait-gnaw", "portrait-thomas", "portrait-cove-ferryman", "portrait-jaana", "portrait-perrin"];
    private static readonly Texture2D[] _covePortraits = new Texture2D[_covePortraitNames.Length];
    private static Texture2D _npcFaces;
    private static Texture2D _demonFace;
    private static readonly string[] _npcPortraitSheets =
        ["portrait-npc-watch", "portrait-npc-outlaws", "portrait-npc-fighters", "portrait-npc-scholars", "portrait-npc-despise"];
    private static readonly Texture2D[] _npcPortraitTextures = new Texture2D[_npcPortraitSheets.Length];
    private static readonly Texture2D[] _trainerPortraitSheets = new Texture2D[PortraitProtocol.TrainerPortraitSheets];
    private static readonly Dictionary<NpcPortrait, Texture2D> _standaloneNpcPortraits = new();
    private static readonly string[] _templateGroups =
        ["human-male", "human-female", "elf-male", "elf-female", "gargoyle-male", "gargoyle-female"];
    private static readonly Texture2D[,] _templateAtlases = new Texture2D[AppearanceTemplates.GroupCount, 3];
    // The first male gargoyle sheet has hand-spaced gutters.
    private static readonly int[] _gargoyleColumns = [0, 291, 560, 831, 1122];
    private static readonly int[] _gargoyleRows = [0, 282, 557, 835, 1120, 1402];
    private readonly Func<PortraitLook> _appearance;
    private readonly ushort? _npc;
    private Texture2D _faceTexture;
    private PortraitLook? _last;

    public SanctuaryPortrait(Mobile subject, int x, int y, int width, int height)
        : this(() => PortraitLook.From(subject), x, y, width, height) { }

    public SanctuaryPortrait(Func<PortraitLook> appearance, int x, int y, int width, int height)
        : this(x, y, width, height) => _appearance = appearance;

    public SanctuaryPortrait(ushort npc, int x, int y, int width, int height)
        : this(x, y, width, height) => _npc = npc;

    private SanctuaryPortrait(int x, int y, int width, int height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
        WantUpdateSize = false;
        AcceptMouseInput = false;
    }

    public override bool AddToRenderLists(RenderLists lists, int x, int y, ref float depth)
    {
        var target = new Rectangle(x, y, Width, Height);
        if (_npc is { } npc)
        {
            if (StylistCatalogue.TryDecodeCompanion(npc, out var companion, out int cut, out int dye))
            {
                if (DrawPainted(lists, companion, cut, dye, target, depth))
                    return true;
                npc = StylistCatalogue.BasePortrait(companion);
            }
            if (PortraitProtocol.IsTrainerPortrait(npc))
            {
                int index = npc - PortraitProtocol.FirstTrainerPortrait;
                int sheet = index / PortraitProtocol.TrainerPortraitsPerSheet;
                int cell = index % PortraitProtocol.TrainerPortraitsPerSheet;
                const int grid = PortraitProtocol.TrainerPortraitGrid;
                var texture = _trainerPortraitSheets[sheet] ??= Load($"portrait-trainers-{sheet:00}");
                int width = texture.Width / grid, height = texture.Height / grid;
                var source = new Rectangle(cell % grid * width + 1, cell / grid * height + 1, width - 2, height - 2);
                DrawFace(lists, texture, source, target, depth);
                return true;
            }
            if (npc >= PortraitProtocol.FirstStandaloneNpcPortrait)
            {
                NpcPortrait identity = (NpcPortrait)npc;
                if (!_standaloneNpcPortraits.TryGetValue(identity, out var texture))
                    _standaloneNpcPortraits[identity] = texture = Load($"portrait-npc-{identity.ToString().ToLowerInvariant()}");
                DrawFace(lists, texture, texture.Bounds, target, depth);
                return true;
            }
            if (npc >= (byte)NpcPortrait.WatchGuardDuncan && npc <= (byte)NpcPortrait.RatmanSkrik)
            {
                int index = npc - (byte)NpcPortrait.WatchGuardDuncan;
                int sheet = index / 4, cell = index % 4;
                var texture = _npcPortraitTextures[sheet] ??= Load(_npcPortraitSheets[sheet]);
                int width = texture.Width / 2, height = texture.Height / 2;
                var source = new Rectangle(cell % 2 * width + 1, cell / 2 * height + 1, width - 2, height - 2);
                DrawFace(lists, texture, source, target, depth);
                return true;
            }
            if (npc == PortraitProtocol.WolfgangPortrait)
            {
                _wolfgangFace ??= Load("portrait-wolfgang");
                DrawFace(lists, _wolfgangFace, _wolfgangFace.Bounds, target, depth);
                return true;
            }
            if (npc == PortraitProtocol.MerydwenPortrait)
            {
                _merydwenFace ??= Load("portrait-merydwen");
                DrawFace(lists, _merydwenFace, _merydwenFace.Bounds, target, depth);
                return true;
            }
            if (npc == PortraitProtocol.AyilaPortrait)
            {
                _ayilaFace ??= Load("portrait-ayila");
                DrawFace(lists, _ayilaFace, _ayilaFace.Bounds, target, depth);
                return true;
            }
            if (npc is >= PortraitProtocol.GnawPortrait and <= PortraitProtocol.PerrinPortrait)
            {
                int index = npc - PortraitProtocol.GnawPortrait;
                var texture = _covePortraits[index] ??= Load(_covePortraitNames[index]);
                DrawFace(lists, texture, texture.Bounds, target, depth);
                return true;
            }
            if (npc == PortraitProtocol.VesperMayorPortrait)
            {
                _vesperMayorFace ??= Load("portrait-vesper-mayor");
                DrawFace(lists, _vesperMayorFace, _vesperMayorFace.Bounds, target, depth);
                return true;
            }
            if (npc == 6)
            {
                _demonFace ??= Load("portrait-demon");
                DrawFace(lists, _demonFace, _demonFace.Bounds, target, depth);
                return true;
            }
            _npcFaces ??= Load("portrait-npcs");
            int tileW = _npcFaces.Width / 4, tileH = _npcFaces.Height / 5;
            var tile = new Rectangle(npc % 4 * tileW + 1, npc / 4 * tileH + 1, tileW - 2, tileH - 2);
            DrawFace(lists, _npcFaces, tile, target, depth);
            return true;
        }

        PortraitLook look = _appearance();
        if (AppearanceTemplates.TryGet(look.Template, out var template))
        {
            if (!look.Styled || !TryDrawHaircut(lists, template, look, target, depth))
                DrawTemplate(lists, template, target, depth);
            return true;
        }
        if (_last != look)
        {
            _faceTexture?.Dispose();
            _faces ??= [new FaceAtlas("portrait-atlas"), new FaceAtlas("portrait-atlas-2")];
            _faceTexture = _faces[look.Face / 4].MakeFace(look);
            _last = look;
        }
        DrawFace(lists, _faceTexture, _faceTexture.Bounds, target, depth);
        return true;
    }

    private static bool TryDrawHaircut(RenderLists lists, AppearanceTemplate template, PortraitLook look, Rectangle target, float depth)
    {
        if (!StylistCatalogue.Supports(template.Id) || look.Hair == template.Hair && look.HairHue == template.HairHue)
            return false;

        int cut = StylistCatalogue.CutIndex(template, look.Hair);
        int dye = look.Hair == 0 ? 0 : StylistCatalogue.PortraitColumn(template, look.HairHue);
        return cut >= 0 && dye >= 0 && DrawPainted(lists, template, cut, dye, target, depth);
    }

    private static bool DrawPainted(RenderLists lists, AppearanceTemplate template, int cut, int dye, Rectangle target, float depth)
    {
        if (!TryGetHaircutPage(template, cut, out var texture))
            return false;
        int firstCut = cut / StylistCatalogue.CutsPerSheet * StylistCatalogue.CutsPerSheet;
        int rows = Math.Min(StylistCatalogue.CutsPerSheet, StylistCatalogue.GetCuts(template).Length - firstCut);
        int width = texture.Width / StylistCatalogue.ColumnCount(template), height = texture.Height / rows;
        var source = new Rectangle(dye * width, cut % StylistCatalogue.CutsPerSheet * height, width, height);
        DrawFitted(lists, texture, source, target, depth);
        return true;
    }

    internal static void ReleaseHaircuts()
    {
        foreach (var texture in StylistSheets.Values)
            texture.Dispose();
        StylistSheets.Clear();
    }

    internal static bool CanPreviewHaircut(PortraitLook look) =>
        AppearanceTemplates.TryGet(look.Template, out var template)
        && (look.Hair == template.Hair && look.HairHue == template.HairHue
            || StylistCatalogue.CutIndex(template, look.Hair) is var cut && cut >= 0
                && (look.Hair == 0 || StylistCatalogue.PortraitColumn(template, look.HairHue) >= 0)
                && TryGetHaircutPage(template, cut, out _));

    internal static bool CanPreviewCompanion(ushort portrait) =>
        !StylistCatalogue.TryDecodeCompanion(portrait, out var template, out int cut, out _)
            || TryGetHaircutPage(template, cut, out _);

    private static bool TryGetHaircutPage(AppearanceTemplate template, int cut, out Texture2D texture)
    {
        int sheet = cut / StylistCatalogue.CutsPerSheet;
        if (StylistSheets.TryGetValue((template.Id, sheet), out texture))
            return true;
        string file = System.IO.Path.Combine(AppContext.BaseDirectory, "Data", "Sanctuary", "Hairstyles", $"{template.Id}-{sheet}.jpg");
        if (!System.IO.File.Exists(file))
            return false;
        using var stream = System.IO.File.OpenRead(file);
        texture = Texture2D.FromStream(Client.Game.GraphicsDevice, stream);
        StylistSheets[(template.Id, sheet)] = texture;
        return true;
    }

    private static void DrawTemplate(RenderLists lists, AppearanceTemplate template, Rectangle target, float depth)
    {
        int atlasIndex = template.Index / 20, cell = template.Index % 20;
        int columns = 4, rows = atlasIndex == 2 ? 4 : 5;
        var texture = _templateAtlases[template.Group, atlasIndex] ??= LoadTexture(
            $"Sanctuary.UI.Templates.{_templateGroups[template.Group]}-{atlasIndex + 1}.png");
        int x = cell % columns, y = cell / columns;
        int left = x * texture.Width / columns, right = (x + 1) * texture.Width / columns;
        int top = y * texture.Height / rows, bottom = (y + 1) * texture.Height / rows;
        if (template.Group == 4 && atlasIndex == 0)
        {
            (left, right) = (_gargoyleColumns[x], _gargoyleColumns[x + 1]);
            (top, bottom) = (_gargoyleRows[y], _gargoyleRows[y + 1]);
        }
        var source = new Rectangle(left + 3, top + 3, right - left - 6, bottom - top - 6);
        DrawFitted(lists, texture, source, target, depth);
    }

    private static void DrawFitted(RenderLists lists, Texture2D texture, Rectangle source, Rectangle target, float depth)
    {
        double scale = Math.Min(target.Width / (double)source.Width, target.Height / (double)source.Height);
        int width = (int)Math.Round(source.Width * scale), height = (int)Math.Round(source.Height * scale);
        var fitted = new Rectangle(target.X + (target.Width - width) / 2, target.Y + (target.Height - height) / 2, width, height);
        DrawFace(lists, texture, source, fitted, depth);
    }

    public override void Dispose()
    {
        _faceTexture?.Dispose();
        _faceTexture = null;
        base.Dispose();
    }

    internal static Texture2D Load(string name) => LoadTexture($"Sanctuary.UI.{name}.png");

    private static Texture2D LoadTexture(string resource)
    {
        using var stream = typeof(SanctuaryPortrait).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing portrait atlas {resource}");
        return Texture2D.FromStream(Client.Game.GraphicsDevice, stream);
    }

    private static void DrawFace(RenderLists lists, Texture2D texture, Rectangle source, Rectangle target, float depth)
    {
        lists.AddGumpNoAtlas(batcher =>
        {
            batcher.Draw(texture, target, source, ShaderHueTranslator.GetHueVector(0), depth);
            return true;
        });
    }

    private sealed class FaceAtlas
    {
        private readonly Color[] _pixels;
        private readonly int _width, _tileWidth, _tileHeight;

        public FaceAtlas(string name)
        {
            using var texture = Load(name);
            _width = texture.Width;
            _tileWidth = texture.Width / 4;
            _tileHeight = texture.Height / 6;
            _pixels = new Color[texture.Width * texture.Height];
            texture.GetData(_pixels);
        }

        public Texture2D MakeFace(PortraitLook look)
        {
            int column = look.Face % 4;
            int row = look.Race switch { RaceType.ELF => 2, RaceType.GARGOYLE => 4, _ => 0 };
            row += look.Female ? 1 : 0;
            var swatch = new Color { PackedValue = Client.Game.UO.FileManager.Hues.GetPolygoneColor(22, look.Skin) };
            bool tint = look.Skin != 0;
            float strength = look.Race == RaceType.GARGOYLE ? 0.78f : look.Race == RaceType.ELF ? 0.64f : 0.49f;
            var tile = new Color[_tileWidth * _tileHeight];

            bool frameHorns = look.Race == RaceType.GARGOYLE && look.Hair != 0;
            float scale = frameHorns ? .90f : 1f;
            int insetY = frameHorns ? (int)(_tileHeight * .13f) : 0;
            int tileX = column * _tileWidth, tileY = row * _tileHeight;
            Color backdrop = _pixels[(tileY + 5) * _width + tileX + 5];
            int crownY = 0;
            for (int y = 0; y < _tileHeight * .35f; y++)
            {
                Color center = _pixels[(tileY + y) * _width + tileX + _tileWidth / 2];
                if (center.R + center.G + center.B > backdrop.R + backdrop.G + backdrop.B + 88)
                {
                    crownY = y;
                    break;
                }
            }
            int forehead = 0;
            int foreheadRow = (tileY + crownY + _tileHeight * 14 / 100) * _width + tileX;
            for (int x = _tileWidth / 10; x < _tileWidth * 9 / 10; x++)
            {
                Color skin = _pixels[foreheadRow + x];
                if (skin.R + skin.G + skin.B > backdrop.R + backdrop.G + backdrop.B + 88)
                    forehead++;
            }

            for (int y = 0; y < _tileHeight; y++)
            for (int x = 0; x < _tileWidth; x++)
            {
                int sourceY = (int)((y - insetY) / scale);
                Color pixel = backdrop;
                if (y >= insetY && sourceY < _tileHeight)
                    pixel = _pixels[(tileY + sourceY) * _width + tileX + x];
                if (tint && pixel.R > 66 && pixel.R > pixel.G + 13 && pixel.G > pixel.B + 6)
                {
                    // Preserve feature contrast while applying the native skin hue.
                    float brightness = pixel.R / 153f;
                    var toned = new Color(Math.Min(255, (int)(swatch.R * brightness)),
                        Math.Min(255, (int)(swatch.G * brightness)), Math.Min(255, (int)(swatch.B * brightness)));
                    pixel = Color.Lerp(pixel, toned, strength);
                }
                tile[y * _tileWidth + x] = pixel;
            }
            PaintedPortraitLayers.Paint(tile, _tileWidth, _tileHeight, look,
                (insetY + crownY * scale) / _tileHeight, forehead / (float)_tileWidth);
            var texture = new Texture2D(Client.Game.GraphicsDevice, _tileWidth, _tileHeight);
            texture.SetData(tile);
            return texture;
        }
    }
}
