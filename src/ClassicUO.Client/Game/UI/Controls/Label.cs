// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Assets;
using ClassicUO.Game.Scenes;
using ClassicUO.Utility;
using System.Collections.Generic;

namespace ClassicUO.Game.UI.Controls
{
    internal class Label : Control
    {
        private readonly RenderedText _gText;
        private readonly float _scale;

        public Label
        (
            string text,
            bool isunicode,
            ushort hue,
            int maxwidth = 0,
            byte font = 0xFF,
            FontStyle style = FontStyle.None,
            TEXT_ALIGN_TYPE align = TEXT_ALIGN_TYPE.TS_LEFT,
            bool ishtml = false,
            float scale = 1f
        )
        {
            _scale = scale;
            _gText = RenderedText.Create
            (
                text,
                hue,
                font,
                isunicode,
                style,
                align,
                (int)(maxwidth / scale),
                isHTML: ishtml
            );

            AcceptMouseInput = false;
            Measure();
        }

        public Label(List<string> parts, string[] lines) : this
        (
            int.TryParse(parts[4], out int lineIndex) && lineIndex >= 0 && lineIndex < lines.Length ? lines[lineIndex] : string.Empty,
            true,
            (ushort) (UInt16Converter.Parse(parts[3]) + 1),
            0,
            style: FontStyle.BlackBorder
        )
        {
            X = int.Parse(parts[1]);
            Y = int.Parse(parts[2]);
            IsFromServer = true;
        }

        public string Text
        {
            get => _gText.Text;
            set
            {
                _gText.Text = value;
                Measure();
            }
        }


        public ushort Hue
        {
            get => _gText.Hue;
            set
            {
                if (_gText.Hue != value)
                {
                    _gText.Hue = value;
                    _gText.CreateTexture();
                }
            }
        }


        public byte Font => _gText.Font;

        public bool Unicode => _gText.IsUnicode;

        private void Measure()
        {
            Width = (int)System.Math.Ceiling(_gText.Width * _scale);
            Height = (int)System.Math.Ceiling(_gText.Height * _scale);
        }

        public override bool AddToRenderLists(RenderLists renderLists, int x, int y, ref float layerDepthRef)
        {
            if (IsDisposed)
            {
                return false;
            }

            renderLists.AddGumpNoAtlas(_gText, x, y, layerDepthRef, Alpha, scale: _scale);

            return base.AddToRenderLists(renderLists, x, y, ref layerDepthRef);
        }

        public override void Dispose()
        {
            base.Dispose();
            _gText.Destroy();
        }
    }
}
