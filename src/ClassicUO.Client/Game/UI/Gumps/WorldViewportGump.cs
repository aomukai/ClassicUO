// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using ClassicUO.Network;
using ClassicUO.Utility;

namespace ClassicUO.Game.UI.Gumps;

internal sealed class WorldViewportGump : Gump
{
    private readonly GameScene _scene;
    private readonly SystemChatControl _chat;

    public WorldViewportGump(World world, GameScene scene) : base(world, 0, 0)
    {
        _scene = scene;
        AcceptMouseInput = CanMove = CanCloseWithEsc = CanCloseWithRightClick = WantUpdateSize = false;
        LayerOrder = UILayer.Under;
        var bounds = Client.Game.ClientBounds;
        UIManager.SystemChat = _chat = Add(new SystemChatControl(this, 0, 0, bounds.Width, bounds.Height));
        FitWindow();
        _chat.Resize();
    }

    internal void FitWindow()
    {
        var bounds = Client.Game.ClientBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0 || (bounds.Width == Width && bounds.Height == Height))
            return;

        _scene.Camera.Bounds.X = _scene.Camera.Bounds.Y = 0;
        _scene.Camera.Bounds.Width = Width = bounds.Width;
        _scene.Camera.Bounds.Height = Height = bounds.Height;
        _scene.UpdateDrawPosition = true;
        UpdateChat();

        if (World.InGame && Client.Game.UO.Version >= ClientVersion.CV_200)
            NetClient.Socket.Send_GameWindowSize((uint)Width, (uint)Height);
    }

    private void UpdateChat()
    {
        int bottom = Height;
        if (UIManager.GetGump<ClassSkillBarGump>() is { IsVisible: true } dock && dock.Y + dock.Height >= Height - 32)
            bottom = Math.Max(75, dock.Y - 4);
        if (_chat.Width != Width || _chat.Height != bottom)
        {
            _chat.Width = Width;
            _chat.Height = bottom;
            _chat.Resize();
        }
    }

    public override void Update()
    {
        FitWindow();
        UpdateChat();
        base.Update();
    }

}

internal class BorderControl : Control
{
    public int BorderSize { get; internal set; }

    const ushort H_BORDER = 0x0A8C;
    const ushort V_BORDER = 0x0A8D;

    public BorderControl(int x, int y, int w, int h, int borderSize)
    {
        X = x;
        Y = y;
        Width = w;
        Height = h;
        BorderSize = borderSize;
        CanMove = true;
        AcceptMouseInput = true;
    }

    public ushort Hue { get; set; }

    public override bool AddToRenderLists(RenderLists renderLists, int x, int y, ref float layerDepthRef)
    {
        Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

        if (Hue != 0)
        {
            hueVector.X = Hue;
            hueVector.Y = 1;
        }
        float layerDepth = layerDepthRef;

        renderLists.AddGumpWithAtlas(
            (batcher) =>
            {
                ref readonly var gumpInfo = ref Client.Game.UO.Gumps.GetGump(H_BORDER);

                // sopra
                batcher.DrawTiled(
                    gumpInfo.Texture,
                    new Rectangle(x, y, Width, BorderSize),
                    gumpInfo.UV,
                    hueVector,
                    layerDepth
                );

                // sotto
                batcher.DrawTiled(
                    gumpInfo.Texture,
                    new Rectangle(x, y + Height - BorderSize, Width, BorderSize),
                    gumpInfo.UV,
                    hueVector,
                    layerDepth
                );

                gumpInfo = ref Client.Game.UO.Gumps.GetGump(V_BORDER);
                //sx
                batcher.DrawTiled(
                    gumpInfo.Texture,
                    new Rectangle(x, y, BorderSize, Height),
                    gumpInfo.UV,
                    hueVector,
                    layerDepth
                );

                //dx
                batcher.DrawTiled(
                    gumpInfo.Texture,
                    new Rectangle(
                        x + Width - BorderSize,
                        y + (gumpInfo.UV.Width >> 1),
                        BorderSize,
                        Height - BorderSize
                    ),
                    gumpInfo.UV,
                    hueVector,
                    layerDepth
                );
                return true;
            }
        );

        return base.AddToRenderLists(renderLists, x, y, ref layerDepthRef);
    }
}
