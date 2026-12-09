// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.IO;
using ClassicUO.Resources;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;
using Microsoft.Xna.Framework.Graphics;
using SDL3;
using Sanctuary;
using System;
using System.Diagnostics;
using System.IO;

namespace ClassicUO
{
    sealed class UltimaOnline
    {
        public Renderer.Animations.Animations Animations { get; private set; }
        public Renderer.Arts.Art Arts { get; private set; }
        public Renderer.Gumps.Gump Gumps { get; private set; }
        public Renderer.Texmaps.Texmap Texmaps { get; private set; }
        public Renderer.Lights.Light Lights { get; private set; }
        public Renderer.MultiMaps.MultiMap MultiMaps { get; private set; }
        public Renderer.Sounds.Sound Sounds { get; private set; }
        public Renderer.FontGlyphAtlas FontGlyphAtlas { get; private set; }
        public World World { get; private set; }
        public GameCursor GameCursor { get; private set; }

        public ClientVersion Version { get; private set; }
        public ClientFlags Protocol { get; set; }
        public string ClientPath { get; private set; }
        public UOFileManager FileManager { get; private set; }


        public UltimaOnline()
        {

        }

        public unsafe void Load(GameController game)
        {
            LoadUOFiles();
            var tiles = FileManager.TileData.StaticData;
            if (CampGraphics.Bonfire < tiles.Length)
            {
                ref var bonfire = ref tiles[CampGraphics.Bonfire];
                bonfire.Flags = TileFlag.Impassable;
                bonfire.Height = CampGraphics.BonfireLogHeight;
                bonfire.Name = "a bonfire";
            }

            for (int i = WorldDecorationGraphics.BucsLandingFirst;
                 i < WorldDecorationGraphics.BucsLandingFirst + WorldDecorationGraphics.BucsLandingCount && i < tiles.Length; i++)
                tiles[i] = tiles[0x07CD];

            foreach (var tile in BucsShipyardLayout.Tiles())
            {
                ref var data = ref tiles[tile.Graphic];
                data.Flags = tile.Kind == 'W' ? TileFlag.Background | TileFlag.Surface
                    : tile.Kind == 'B' ? TileFlag.Impassable : TileFlag.Background;
                data.Height = (byte)(tile.Kind == 'W' ? 1 : tile.Kind == 'B' ? 16 : 0);
                data.Weight = byte.MaxValue;
                data.Name = "shipbroker's yard";
            }

            int hoardEnd = WorldDecorationGraphics.DragonHoardGroundFirst + WorldDecorationGraphics.DragonHoardGroundCount;
            for (int graphic = WorldDecorationGraphics.DragonHoard; graphic < hoardEnd && graphic < tiles.Length; graphic++)
            {
                ref var hoard = ref tiles[graphic];
                hoard.Flags = TileFlag.Background;
                hoard.Height = 0;
                hoard.Weight = byte.MaxValue;
                hoard.Name = "a dragon's hoard";
            }

            for (int graphic = WorldDecorationGraphics.DiabloCarpetFirst;
                graphic < WorldDecorationGraphics.DiabloBloodEnd && graphic < tiles.Length; graphic++)
            {
                ref var tile = ref tiles[graphic];
                tile.Flags = TileFlag.Background;
                tile.Weight = byte.MaxValue;
                tile.Height = 0;
                tile.Name = "ritual floor art";
            }

            if (WorldDecorationGraphics.LeoricThrone < tiles.Length)
            {
                ref var throne = ref tiles[WorldDecorationGraphics.LeoricThrone];
                throne.Flags = TileFlag.Impassable;
                throne.Height = WorldDecorationGraphics.LeoricThroneBlockHeight;
                throne.Weight = byte.MaxValue;
                throne.Name = "the broken lion throne";
            }

            if (WorldDecorationGraphics.DiabloLavaBarrier < tiles.Length)
            {
                ref var lava = ref tiles[WorldDecorationGraphics.DiabloLavaBarrier];
                lava.Flags = TileFlag.Impassable;
                lava.Weight = byte.MaxValue;
                lava.Height = 20;
                lava.Name = "lava";
            }

            for (int id = WorldDecorationGraphics.DaggerMeadow; id < WorldDecorationGraphics.DaggerMeadow + 256 && id < tiles.Length; id++)
                tiles[id].Flags = TileFlag.Background;
            for (int id = WorldDecorationGraphics.DaggerHallRoof; id < WorldDecorationGraphics.DaggerGable + 24 && id < tiles.Length; id++)
                if (WorldDecorationGraphics.IsDaggerRoof((ushort)id))
                    tiles[id].Flags = TileFlag.Roof;

            for (int graphic = WorldDecorationGraphics.DaggerGroundFirst;
                graphic <= WorldDecorationGraphics.DaggerMooring && graphic < tiles.Length; graphic++)
            {
                ref var tile = ref tiles[graphic];
                tile.Flags = graphic < WorldDecorationGraphics.DaggerRoofFirst ? TileFlag.Background | TileFlag.Surface
                    : graphic < WorldDecorationGraphics.DaggerLintel ? TileFlag.Roof
                    : graphic == WorldDecorationGraphics.DaggerLintel ? 0 : TileFlag.Impassable;
                tile.Weight = byte.MaxValue;
                tile.Height = (byte)(tile.Flags == TileFlag.Impassable ? 16 : 0);
                tile.Name = "Dagger Isle timberwork";
            }

            const int TEXTURE_WIDTH = 512;
            const int TEXTURE_HEIGHT = 1024;
            const int LIGHTS_TEXTURE_WIDTH = 32;
            const int LIGHTS_TEXTURE_HEIGHT = 63;

            var hueSamplers = new Texture2D[2];
            hueSamplers[0] = new Texture2D(game.GraphicsDevice, TEXTURE_WIDTH, TEXTURE_HEIGHT);
            hueSamplers[1] = new Texture2D(game.GraphicsDevice, LIGHTS_TEXTURE_WIDTH, LIGHTS_TEXTURE_HEIGHT);

            var buffer = new uint[Math.Max(
                LIGHTS_TEXTURE_WIDTH * LIGHTS_TEXTURE_HEIGHT,
                TEXTURE_WIDTH * TEXTURE_HEIGHT
            )];

            fixed (uint* ptr = buffer)
            {
                FileManager.Hues.CreateShaderColors(buffer);

                hueSamplers[0].SetDataPointerEXT(
                    0,
                    null,
                    (IntPtr)ptr,
                    TEXTURE_WIDTH * TEXTURE_HEIGHT * sizeof(uint)
                );

                LightColors.CreateLightTextures(buffer, LIGHTS_TEXTURE_HEIGHT);
                hueSamplers[1].SetDataPointerEXT(
                    0,
                    null,
                    (IntPtr)ptr,
                    LIGHTS_TEXTURE_WIDTH * LIGHTS_TEXTURE_HEIGHT * sizeof(uint)
                );
            }

            game.GraphicsDevice.Textures[1] = hueSamplers[0];
            game.GraphicsDevice.Textures[2] = hueSamplers[1];

            Animations = new Renderer.Animations.Animations(FileManager.Animations, game.GraphicsDevice);
            Arts = new Renderer.Arts.Art(FileManager.Arts, FileManager.Hues, game.GraphicsDevice);
            Gumps = new Renderer.Gumps.Gump(FileManager.Gumps, game.GraphicsDevice);
            Texmaps = new Renderer.Texmaps.Texmap(FileManager.Texmaps, game.GraphicsDevice);
            Lights = new Renderer.Lights.Light(FileManager.Lights, game.GraphicsDevice);
            MultiMaps = new Renderer.MultiMaps.MultiMap(FileManager.MultiMaps, game.GraphicsDevice);
            Sounds = new Renderer.Sounds.Sound(FileManager.Sounds);
            FontGlyphAtlas = new Renderer.FontGlyphAtlas(FileManager.Fonts, game.GraphicsDevice);

            LightColors.LoadLights();

            World = new World();
            GameCursor = new GameCursor(World, game.DpiScale);
        }

        public void Unload()
        {
            FileManager.Dispose();
            World?.Map?.Destroy();
        }


        private void LoadUOFiles()
        {
            string clientPath = Settings.GlobalSettings.UltimaOnlineDirectory;
            Log.Trace($"Ultima Online installation folder: {clientPath}");

            Log.Trace("Loading files...");

            if (!string.IsNullOrWhiteSpace(Settings.GlobalSettings.ClientVersion))
            {
                // sanitize client version
                Settings.GlobalSettings.ClientVersion = Settings.GlobalSettings.ClientVersion.Replace(",", ".").Replace(" ", "").ToLower();
            }

            string clientVersionText = Settings.GlobalSettings.ClientVersion;

            // check if directory is good
            if (!Directory.Exists(clientPath))
            {
                Log.Error("Invalid client directory: " + clientPath);
                Client.ShowErrorMessage(string.Format(ResErrorMessages.ClientPathIsNotAValidUODirectory, clientPath));

                throw new InvalidClientDirectory($"'{clientPath}' is not a valid directory");
            }

            // try to load the client version
            if (!ClientVersionHelper.IsClientVersionValid(clientVersionText, out ClientVersion clientVersion))
            {
                Log.Warn($"Client version [{clientVersionText}] is invalid, let's try to read the client.exe");

                // mmm something bad happened, try to load from client.exe
                if (!ClientVersionHelper.TryParseFromFile(Path.Combine(clientPath, "client.exe"), out clientVersionText) || !ClientVersionHelper.IsClientVersionValid(clientVersionText, out clientVersion))
                {
                    Log.Error("Invalid client version: " + clientVersionText);
                    Client.ShowErrorMessage(string.Format(ResGumps.ImpossibleToDefineTheClientVersion0, clientVersionText));

                    throw new InvalidClientVersion($"Invalid client version: '{clientVersionText}'");
                }

                Log.Trace($"Found a valid client.exe [{clientVersionText} - {clientVersion}]");

                // update the wrong/missing client version in settings.json
                Settings.GlobalSettings.ClientVersion = clientVersionText;
            }

            Version = clientVersion;
            ClientPath = clientPath;

            Protocol = ClientFlags.CF_T2A;

            if (Version >= ClientVersion.CV_200)
            {
                Protocol |= ClientFlags.CF_RE;
            }

            if (Version >= ClientVersion.CV_300)
            {
                Protocol |= ClientFlags.CF_TD;
            }

            if (Version >= ClientVersion.CV_308)
            {
                Protocol |= ClientFlags.CF_LBR;
            }

            if (Version >= ClientVersion.CV_308Z)
            {
                Protocol |= ClientFlags.CF_AOS;
            }

            if (Version >= ClientVersion.CV_405A)
            {
                Protocol |= ClientFlags.CF_SE;
            }

            if (Version >= ClientVersion.CV_60144)
            {
                Protocol |= ClientFlags.CF_SA;
            }

            Log.Trace($"Client path: '{clientPath}'");
            Log.Trace($"Client version: {clientVersion}");
            Log.Trace($"Protocol: {Protocol}");

            var filesOverride = new UOFilesOverrideMap(Settings.GlobalSettings.OverrideFile);
            filesOverride.Load();
            FileManager = new UOFileManager(clientVersion, clientPath, filesOverride);
            FileManager.Load(Settings.GlobalSettings.UseVerdata, Settings.GlobalSettings.Language, Settings.GlobalSettings.MapsLayouts);

            StaticFilters.Load(FileManager.TileData);
            BuffTable.Load();
            ChairTable.Load();

            //ATTENTION: you will need to enable ALSO ultimalive server-side, or this code will have absolutely no effect!
            UltimaLive.Enable();
        }
    }


    internal static class Client
    {
        public static GameController Game { get; private set; }


        public static void Run(IPluginHost pluginHost)
        {
            Debug.Assert(Game == null);

            Log.Trace("Running game...");

            using (Game = new GameController(pluginHost))
            {
                // https://github.com/FNA-XNA/FNA/wiki/7:-FNA-Environment-Variables#fna_graphics_enable_highdpi
                CUOEnviroment.IsHighDPI = Environment.GetEnvironmentVariable("FNA_GRAPHICS_ENABLE_HIGHDPI") == "1";

                if (CUOEnviroment.IsHighDPI)
                {
                    Log.Trace("HIGH DPI - ENABLED");
                }

                Game.Run();
            }

            Log.Trace("Exiting game...");
        }

        public static void ShowErrorMessage(string msg)
        {
            SDL.SDL_ShowSimpleMessageBox(SDL.SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR, "ERROR", msg, IntPtr.Zero);
        }
    }
}