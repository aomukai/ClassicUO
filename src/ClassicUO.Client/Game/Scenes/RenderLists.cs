// SPDX-License-Identifier: BSD-2-Clause
using ClassicUO.Game;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Map;
using ClassicUO.Renderer;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Sanctuary;

namespace ClassicUO.Game.Scenes
{
    /// <summary>
    /// A queued draw into the non-atlas gump layer. Prefer the typed text path:
    /// store a reference to the <see cref="RenderedText"/> plus its draw parameters.
    /// This avoids allocating a closure per frame and makes it safe to skip entries
    /// whose text was destroyed/recycled (pooled via <see cref="RenderedText"/>'s
    /// internal pool) between queue and flush.
    ///
    /// Callers that need an arbitrary non-text draw (clipping, compound operations,
    /// solid color rectangles, etc.) use the <see cref="Callback"/> path.
    /// </summary>
    internal readonly struct NoAtlasGumpCommand
    {
        public readonly RenderedText Text;
        public readonly int X;
        public readonly int Y;
        public readonly float LayerDepth;
        public readonly float Alpha;
        public readonly ushort Hue;
        public readonly float Scale;
        public readonly Func<UltimaBatcher2D, bool> Callback;

        public NoAtlasGumpCommand(RenderedText text, int x, int y, float layerDepth, float alpha, ushort hue, float scale)
        {
            Text = text;
            X = x;
            Y = y;
            LayerDepth = layerDepth;
            Alpha = alpha;
            Hue = hue;
            Scale = scale;
            Callback = null;
        }

        public NoAtlasGumpCommand(Func<UltimaBatcher2D, bool> callback)
        {
            Text = null;
            X = 0;
            Y = 0;
            LayerDepth = 0f;
            Alpha = 0f;
            Hue = 0;
            Scale = 1f;
            Callback = callback;
        }
    }

    /// <summary>
    /// Represents an ordered queue of GameObjects to be rendered.
    /// The order is determined by the draw order, not by the insertion order.
    /// Implementation for sorting and processing is passed as delegates.
    /// </summary>
    internal class RenderLists
    {
        private readonly List<GameObject> _tiles = [];
        private readonly List<GameObject> _stretchedTiles = [];
        private readonly List<GameObject> _groundDecorations = [];
        private Item _chamberAnchor;
        private Texture2D _chamberPainting, _mausoleumPainting, _throneRoomFloor;
        // Registered half-resolution origins, in tools/build_diablo_lava_light.py order.
        private static readonly Point[] LavaOrigins = [new(710, 593), new(1114, 676), new(708, 1098), new(501, 686)];
        private readonly Texture2D[] _lavaGlows = new Texture2D[LavaOrigins.Length];
        private readonly Texture2D[] _mausoleumPiers = new Texture2D[3];
        // Offsets from the painting's top left, in source texels.
        private static readonly (Point Origin, int Texture)[] PierArt =
            [(new(472, 1280), 0), (new(1200, 1280), 1), (new(840, 1980), 2), (new(840, 924), 2)];
        private readonly List<GameObject> _dragonNests = [];
        private readonly List<GameObject> _statics = [];
        private readonly List<GameObject> _animations = [];
        private readonly List<GameObject> _effects = [];
        private readonly List<GameObject> _transparentObjects = [];
        private readonly List<Func<UltimaBatcher2D, bool>> _gumpSprites = [];
        private readonly List<NoAtlasGumpCommand> _gumpTexts = [];

        public void Clear()
        {
            _tiles.Clear();
            _stretchedTiles.Clear();
            _groundDecorations.Clear();
            _chamberAnchor = null;
            _dragonNests.Clear();
            _statics.Clear();
            _animations.Clear();
            _effects.Clear();
            _transparentObjects.Clear();
            _gumpSprites.Clear();
            _gumpTexts.Clear();
        }

        public void Add(GameObject toRender, bool isTransparent = false)
        {
            // Collision and picking still use the server's individual terrain items.
            // Catch fading items here too, before they enter the transparent pass.
            if (toRender is Item { OnGround: true } tile && (tile.IsDiabloChamberScenery || tile.IsMausoleumScenery || tile.IsThroneRoomFloor))
            {
                _chamberAnchor ??= tile;
                // Lava blockers also contribute light to nearby actors and stone.
                if (tile.Graphic != WorldDecorationGraphics.DiabloLavaBarrier)
                    return;
            }

            if (isTransparent)
            {
                _transparentObjects.Add(toRender);
                return;
            }

            switch (toRender)
            {
                case Land land:
                    if (land.IsStretched)
                    {
                        _stretchedTiles.Add(toRender);
                    }
                    else
                    {
                        _tiles.Add(toRender);
                    }
                    break;

                case Static:
                case Multi:
                    _statics.Add(toRender);
                    break;

                case Mobile:
                    _animations.Add(toRender);
                    break;

                case Item { OnGround: true, Graphic: WorldDecorationGraphics.DragonHoard }:
                    _dragonNests.Add(toRender);
                    break;

                case Item { OnGround: true } ground when WorldDecorationGraphics.IsDragonHoardGround(ground.Graphic):
                    _groundDecorations.Add(toRender);
                    break;

                case Item item:
                    if (item.IsCorpse)
                    {
                        _animations.Add(toRender);
                    }
                    else
                    {
                        _statics.Add(toRender);
                    }
                    break;

                case GameEffect:
                    _effects.Add(toRender);
                    break;

                default:
                    break;
            }
        }

        /// <summary>
        /// This is an intermediate, crappy solution. Rewriting gump rendering would be way too much at this point.
        /// Adding gump elements that use atlas textures for efficient rendering.
        /// </summary>
        /// <param name="toRender"></param>
        public void AddGumpWithAtlas(Func<UltimaBatcher2D, bool> toRender)
        {
            _gumpSprites.Add(toRender);
        }

        /// <summary>
        /// Queue a <see cref="RenderedText"/> draw into the non-atlas gump layer.
        /// This is the preferred path: allocation-free (struct value), insertion-order
        /// preserved alongside <see cref="AddGumpNoAtlas(Func{UltimaBatcher2D, bool})"/>
        /// fallback entries, and flushed with a validity guard against destroyed/recycled
        /// text references.
        /// </summary>
        public void AddGumpNoAtlas(RenderedText text, int x, int y, float layerDepth, float alpha = 1f, ushort hue = 0, float scale = 1f)
        {
            if (text == null)
            {
                return;
            }

            _gumpTexts.Add(new NoAtlasGumpCommand(text, x, y, layerDepth, alpha, hue, scale));
        }

        /// <summary>
        /// Fallback: queue an arbitrary draw closure into the non-atlas gump layer.
        /// Use this for compound operations (clipping, nested render lists, solid-color
        /// rectangles) that don't fit the <see cref="RenderedText"/> fast path. New code
        /// should prefer the typed overload when drawing text.
        /// </summary>
        public void AddGumpNoAtlas(Func<UltimaBatcher2D, bool> toRender)
        {
            if (toRender == null)
            {
                return;
            }

            _gumpTexts.Add(new NoAtlasGumpCommand(toRender));
        }

        // Test accessors. Kept internal; allow unit tests to inspect what was queued
        // without requiring a live graphics device to invoke the flush path.
        internal int GumpTextsCount => _gumpTexts.Count;
        internal NoAtlasGumpCommand PeekGumpText(int index) => _gumpTexts[index];

        public int DrawRenderLists(UltimaBatcher2D batcher, sbyte maxGroundZ)
        {
            int result = DrawRenderList(batcher, _tiles, maxGroundZ) +
                   DrawRenderList(batcher, _stretchedTiles, maxGroundZ) +
                   DrawGroundDecorations(batcher, maxGroundZ) +
                   DrawRenderList(batcher, _statics, maxGroundZ) +
                   DrawRenderList(batcher, _animations, maxGroundZ) +
                   DrawRenderList(batcher, _effects, maxGroundZ);

            if (maxGroundZ >= 0 && _chamberAnchor is { IsMausoleumScenery: true } mausoleum)
                DrawMausoleumPiers(batcher, mausoleum);

            if (_transparentObjects.Count > 0 || _gumpSprites.Count > 0 || _gumpTexts.Count > 0)
            {
                result += DrawRenderList(batcher, _transparentObjects, maxGroundZ);
                result += DrawRenderListWithAtlas(batcher, _gumpSprites);
                result += DrawRenderListNoAtlas(batcher, _gumpTexts);
            }

            return result;
        }

        public int DrawRenderLists(UltimaBatcher2D batcher, sbyte maxGroundZ, List<Chunk> visibleChunks, int offsetX, int offsetY)
        {
            int result = 0;

            // Build visible indices for all chunks (skip rebuild if visibility unchanged)
            foreach (var chunk in visibleChunks)
            {
                var mesh = chunk.Mesh;
                if (mesh.Land.Count > 0)
                    mesh.Land.BuildVisibleIndices();
                if (mesh.Statics.Count > 0)
                    mesh.Statics.BuildVisibleIndices();
            }

            // Draw chunk mesh land tiles from GPU buffers with per-frame visibility
            batcher.SetWorldOffset(offsetX, offsetY);
            foreach (var chunk in visibleChunks)
                result += DrawMeshLayer(batcher, chunk.Mesh.Land);
            batcher.ResetWorldOffset();

            // Draw excluded land tiles (animated water, etc.)
            result += DrawRenderList(batcher, _tiles, maxGroundZ);
            result += DrawRenderList(batcher, _stretchedTiles, maxGroundZ);
            result += DrawGroundDecorations(batcher, maxGroundZ);

            // Draw chunk mesh statics from GPU buffers with per-frame visibility
            batcher.SetWorldOffset(offsetX, offsetY);
            foreach (var chunk in visibleChunks)
                result += DrawMeshLayer(batcher, chunk.Mesh.Statics);
            batcher.ResetWorldOffset();

            // Draw excluded statics + animations + effects
            result += DrawRenderList(batcher, _statics, maxGroundZ) +
                   DrawRenderList(batcher, _animations, maxGroundZ) +
                   DrawRenderList(batcher, _effects, maxGroundZ);

            if (maxGroundZ >= 0 && _chamberAnchor is { IsMausoleumScenery: true } mausoleum)
                DrawMausoleumPiers(batcher, mausoleum);

            if (_transparentObjects.Count > 0 || _gumpSprites.Count > 0 || _gumpTexts.Count > 0)
            {
                //batcher.SetStencil(DepthStencilState.DepthRead);
                result += DrawRenderList(batcher, _transparentObjects, maxGroundZ);
                result += DrawRenderListWithAtlas(batcher, _gumpSprites);
                result += DrawRenderListNoAtlas(batcher, _gumpTexts);
                //batcher.SetStencil(null);
            }

            return result;
        }

        private int DrawGroundDecorations(UltimaBatcher2D batcher, sbyte maxGroundZ)
        {
            if (_groundDecorations.Count == 0 && _dragonNests.Count == 0 && _chamberAnchor == null)
                return 0;

            // Cover the terrain without writing depth that could hide scenery or creatures.
            batcher.SetStencil(DepthStencilState.None);
            int count = DrawRenderList(batcher, _groundDecorations, maxGroundZ) +
                DrawRenderList(batcher, _dragonNests, maxGroundZ);
            if (_chamberAnchor != null && maxGroundZ >= 0)
            {
                if (_chamberAnchor.IsThroneRoomFloor)
                    DrawThroneRoomFloor(batcher, _chamberAnchor);
                else if (_chamberAnchor.IsMausoleumScenery)
                    DrawMausoleum(batcher, _chamberAnchor);
                else
                    DrawDiabloChamber(batcher, _chamberAnchor);
                count++;
            }
            batcher.SetStencil(DepthStencilState.Default);
            return count;
        }

        private void DrawThroneRoomFloor(UltimaBatcher2D batcher, Item tile)
        {
            if (_throneRoomFloor == null)
            {
                using var stream = typeof(RenderLists).Assembly.GetManifestResourceStream("Sanctuary.World.ThroneRoom.png");
                _throneRoomFloor = Texture2D.FromStream(batcher.GraphicsDevice, stream);
            }
            // Register the back corner of the painted floor to the back point of tile (0, 0).
            int dx = WorldDecorationGraphics.ThroneRoomX - tile.X;
            int dy = WorldDecorationGraphics.ThroneRoomY - tile.Y;
            int x = tile.RealScreenPosition.X + 22 + (dx - dy - WorldDecorationGraphics.ThroneRoomHeight) * 22;
            int y = tile.RealScreenPosition.Y + (dx + dy) * 22;
            batcher.Draw(_throneRoomFloor, new Rectangle(x, y, _throneRoomFloor.Width, _throneRoomFloor.Height),
                ShaderHueTranslator.GetHueVector(0), 0);
        }

        private void DrawMausoleum(UltimaBatcher2D batcher, Item tile)
        {
            if (_mausoleumPainting == null)
            {
                using var stream = typeof(RenderLists).Assembly.GetManifestResourceStream("Sanctuary.World.Mausoleum.jpg");
                _mausoleumPainting = Texture2D.FromStream(batcher.GraphicsDevice, stream);
            }

            var origin = MausoleumArtOrigin(tile);
            batcher.Draw(_mausoleumPainting, new Rectangle(origin.X, origin.Y, 3920, 5760),
                ShaderHueTranslator.GetHueVector(0), 0);
        }

        private static Point MausoleumArtOrigin(Item tile)
        {
            int dx = WorldDecorationGraphics.MausoleumX + WorldDecorationGraphics.MausoleumMid - tile.X;
            int dy = WorldDecorationGraphics.MausoleumY + WorldDecorationGraphics.MausoleumMid - tile.Y;
            int x = tile.RealScreenPosition.X + 22 + (dx - dy) * 22;
            int y = tile.RealScreenPosition.Y + 22 + (dx + dy) * 22 + tile.Z * 4;
            return new Point(x - 1960, y - 3760);
        }

        private void DrawMausoleumPiers(UltimaBatcher2D batcher, Item tile)
        {
            var origin = MausoleumArtOrigin(tile);
            // Leave a silhouette visible when an actor passes behind tall cover.
            // The world depth buffer keeps actors on the near side fully visible.
            batcher.SetStencil(DepthStencilState.DepthRead);
            for (int i = 0; i < PierArt.Length; ++i)
            {
                var (pos, textureIndex) = PierArt[i];
                if (_mausoleumPiers[textureIndex] == null)
                {
                    using var stream = typeof(RenderLists).Assembly.GetManifestResourceStream($"Sanctuary.World.pier-{textureIndex}.png");
                    _mausoleumPiers[textureIndex] = Texture2D.FromStream(batcher.GraphicsDevice, stream);
                }
                var texture = _mausoleumPiers[textureIndex];
                var pier = WorldDecorationGraphics.MausoleumPiers[i];
                float depth = WorldDecorationGraphics.MausoleumX + WorldDecorationGraphics.MausoleumY + pier.X + pier.Y + 1.27f;
                batcher.Draw(texture, new Rectangle(origin.X + pos.X * 2, origin.Y + pos.Y * 2,
                    texture.Width * 2, texture.Height * 2), ShaderHueTranslator.GetHueVector(0, false, 0.68f), depth);
            }
            batcher.SetStencil(DepthStencilState.Default);
        }

        private void DrawDiabloChamber(UltimaBatcher2D batcher, Item tile)
        {
            if (_chamberPainting == null)
            {
                using var stream = typeof(RenderLists).Assembly.GetManifestResourceStream("Sanctuary.World.VolcanicChamber.png")
                    ?? throw new InvalidOperationException("Missing Diablo chamber painting");
                _chamberPainting = Texture2D.FromStream(batcher.GraphicsDevice, stream);
                for (int i = 0; i < _lavaGlows.Length; ++i)
                {
                    using var glow = typeof(RenderLists).Assembly.GetManifestResourceStream($"Sanctuary.World.lava-glow-{i}.png")
                        ?? throw new InvalidOperationException("Missing Diablo lava lighting");
                    _lavaGlows[i] = Texture2D.FromStream(batcher.GraphicsDevice, glow);
                }
            }

            int dx = WorldDecorationGraphics.DiabloCaveX + WorldDecorationGraphics.DiabloCaveSize / 2 - tile.X;
            int dy = WorldDecorationGraphics.DiabloCaveY + WorldDecorationGraphics.DiabloCaveSize / 2 - tile.Y;
            int centerX = tile.RealScreenPosition.X + 22 + (dx - dy) * 22;
            int centerY = tile.RealScreenPosition.Y + 22 + (dx + dy) * 22 + tile.Z * 4;
            // Source artwork is registered at half the native ground resolution.
            int w = _chamberPainting.Width, h = _chamberPainting.Height;
            int left = centerX - w, top = centerY - h;
            batcher.Draw(_chamberPainting, new Rectangle(left, top, w * 2, h * 2),
                ShaderHueTranslator.GetHueVector(0), 0);
            double seconds = Time.Ticks * .001;
            for (int i = 0; i < _lavaGlows.Length; ++i)
            {
                var glow = _lavaGlows[i];
                var origin = LavaOrigins[i];
                float intensity = (float)(.32 + .20 * Math.Sin(seconds * (1.39 + .09 * i) + 1.67 * i)
                    + .09 * Math.Sin(seconds * 3.15 - 2.27 * i));
                batcher.Draw(glow, new Rectangle(left + 2 * origin.X, top + 2 * origin.Y, 2 * glow.Width, 2 * glow.Height),
                    ShaderHueTranslator.GetHueVector(0, false, intensity), 0);
            }
        }

        public void ReleaseChamberPainting()
        {
            for (int i = 0; i < _mausoleumPiers.Length; ++i)
            {
                _mausoleumPiers[i]?.Dispose();
                _mausoleumPiers[i] = null;
            }
            _throneRoomFloor?.Dispose();
            _throneRoomFloor = null;
            _mausoleumPainting?.Dispose();
            _mausoleumPainting = null;
            for (int i = 0; i < _lavaGlows.Length; ++i)
            {
                _lavaGlows[i]?.Dispose();
                _lavaGlows[i] = null;
            }
            _chamberPainting?.Dispose();
            _chamberPainting = null;
        }

        private static int DrawMeshLayer(UltimaBatcher2D batcher, MeshLayer layer)
        {
            if (layer.VisibleSpriteCount == 0 || layer.VertexBuffer == null || layer.VertexBuffer.IsDisposed)
                return 0;

            layer.FlushAlphaChanges();

            var indexBuffer = batcher.GetDynamicIndexBuffer(layer.VisibleSpriteCount * 6);
            layer.UploadVisibleIndices(indexBuffer);

            batcher.GraphicsDevice.SetVertexBuffer(layer.VertexBuffer);
            batcher.GraphicsDevice.Indices = indexBuffer;

            for (int i = 0; i < layer.VisibleRunCount; i++)
            {
                ref var run = ref layer.VisibleRuns[i];
                batcher.DrawDirectIndexed(run.Texture, run.Start * 6, run.Count * 2, layer.Count * 4);
            }

            return layer.VisibleSpriteCount;
        }

        private static int DrawRenderList(UltimaBatcher2D batcher, List<GameObject> renderList, sbyte maxGroundZ)
        {
            int done = 0;

            foreach (var obj in renderList)
            {
                if (obj.Z <= maxGroundZ)
                {
                    float depth = obj.CalculateDepthZ();

                    if (obj.Draw(batcher, obj.RealScreenPosition.X, obj.RealScreenPosition.Y, depth))
                    {
                        done++;
                    }
                }
            }

            return done;
        }

        private static int DrawRenderListWithAtlas(UltimaBatcher2D batcher, List<Func<UltimaBatcher2D, bool>> renderList)
        {
            int done = 0;

            foreach (var obj in renderList)
            {
                if (obj.Invoke(batcher))
                {
                    done++;
                }
            }

            return done;
        }

        private static int DrawRenderListNoAtlas(UltimaBatcher2D batcher, List<NoAtlasGumpCommand> renderList)
        {
            int done = 0;

            // AsSpan avoids the List<T> enumerator allocation on the hot path.
            var span = CollectionsMarshal.AsSpan(renderList);
            for (int i = 0; i < span.Length; i++)
            {
                ref readonly var cmd = ref span[i];

                if (cmd.Text != null)
                {
                    // Typed fast path. HasContent rejects destroyed/empty text, which is
                    // possible when the underlying instance was returned to the pool
                    // between queue and flush.
                    if (!cmd.Text.HasContent)
                    {
                        continue;
                    }

                    if (cmd.Text.Draw(batcher, cmd.X, cmd.Y, cmd.LayerDepth, cmd.Alpha, cmd.Hue, cmd.Scale))
                    {
                        done++;
                    }
                }
                else if (cmd.Callback != null && cmd.Callback.Invoke(batcher))
                {
                    done++;
                }
            }

            return done;
        }
    }
}
