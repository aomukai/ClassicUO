// SPDX-License-Identifier: BSD-2-Clause

using System;

namespace ClassicUO.Game.Data
{
    internal class BuffIcon : IEquatable<BuffIcon>
    {
        public BuffIcon(BuffIconType type, ushort graphic, long timer, string text)
        {
            Type = type;
            Graphic = graphic;
            Timer = (timer <= 0 ? 0xFFFF_FFFF : Time.Ticks + timer * 1000);
            Text = text;
        }

        internal BuffIcon(ushort graphic, uint milliseconds, string text, bool harmful, bool onTarget)
        {
            Graphic = graphic;
            Timer = milliseconds == 0 ? 0xFFFF_FFFF : (long)Time.Ticks + milliseconds;
            Text = text;
            IsSanctuary = true;
            Harmful = harmful;
            OnTarget = onTarget;
        }

        public bool Equals(BuffIcon other)
        {
            return other != null && Type == other.Type;
        }

        public readonly ushort Graphic;

        public readonly string Text;

        public readonly long Timer;

        public readonly BuffIconType Type;
        internal readonly bool IsSanctuary, Harmful, OnTarget;
    }
}
