// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using System.Globalization;
using ClassicUO.Network;

namespace ClassicUO.Game.Managers
{
    internal sealed class ObjectPropertiesListManager
    {
        private readonly Dictionary<uint, ItemProperty> _itemsProperties = new Dictionary<uint, ItemProperty>();


        public void Add(uint serial, uint revision, string name, string data, int namecliloc, int[] clilocs = null,
            uint? nameColor = null)
        {
            if (!_itemsProperties.TryGetValue(serial, out ItemProperty prop))
            {
                prop = new ItemProperty();
                _itemsProperties[serial] = prop;
            }
            else
            {

            }

            prop.Serial = serial;
            prop.Revision = revision;
            prop.Name = name;
            prop.NameColor = nameColor;
            prop.Data = data;
            prop.NameCliloc = namecliloc;
            prop.Clilocs = clilocs;
        }

        internal static string ReadNameColor(string name, out uint? color)
        {
            const string prefix = "<basefont color=#";
            const string suffix = "</basefont>";
            const int digits = 6;
            int endTag = prefix.Length + digits;
            color = null;
            if (name.Length <= endTag + 1 + suffix.Length || name[endTag] != '>'
                || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                || !name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                || !uint.TryParse(name.AsSpan(prefix.Length, digits), NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture, out uint rgb))
                return name;

            color = rgb;
            return name[(endTag + 1)..^suffix.Length];
        }


        public bool Contains(uint serial)
        {
            if (_itemsProperties.TryGetValue(serial, out ItemProperty p))
            {
                return true; //p.Revision != 0;  <-- revision == 0 can contain the name.
            }

            // if we don't have the OPL of this item, let's request it to the server.
            // Original client seems asking for OPL when character is not running.
            // We'll ask OPL when mouse is over an object.
            PacketHandlers.AddMegaClilocRequest(serial);

            return false;
        }

        public bool IsRevisionEquals(uint serial, uint revision)
        {
            if (_itemsProperties.TryGetValue(serial, out ItemProperty prop))
            {
                return (revision & ~0x40000000) == prop.Revision || // remove the mask
                       revision == prop.Revision;                   // if mask removing didn't work, try a simple compare.
            }

            return false;
        }

        public bool TryGetRevision(uint serial, out uint revision)
        {
            if (_itemsProperties.TryGetValue(serial, out ItemProperty p))
            {
                revision = p.Revision;

                return true;
            }

            revision = 0;

            return false;
        }

        public bool TryGetNameAndData(uint serial, out string name, out string data) =>
            TryGetNameAndData(serial, out name, out data, out _);

        public bool TryGetNameAndData(uint serial, out string name, out string data, out uint? nameColor)
        {
            if (_itemsProperties.TryGetValue(serial, out ItemProperty p))
            {
                name = p.Name;
                data = p.Data;
                nameColor = p.NameColor;

                return true;
            }

            name = data = null;
            nameColor = null;

            return false;
        }

        public int GetNameCliloc(uint serial)
        {
            if (_itemsProperties.TryGetValue(serial, out ItemProperty p))
            {
                return p.NameCliloc;
            }

            return 0;
        }

        public int[] GetClilocs(uint serial)
        {
            if (_itemsProperties.TryGetValue(serial, out ItemProperty p) && p.Clilocs != null)
            {
                return p.Clilocs;
            }

            return Array.Empty<int>();
        }

        public void Remove(uint serial)
        {
            _itemsProperties.Remove(serial);
        }

        public void Clear()
        {
            _itemsProperties.Clear();
        }
    }

    internal class ItemProperty
    {
        public bool IsEmpty => string.IsNullOrEmpty(Name) && string.IsNullOrEmpty(Data);
        public string Data;
        public string Name;
        public uint? NameColor;
        public uint Revision;
        public uint Serial;
        public int NameCliloc;
        public int[] Clilocs;

        public string CreateData(bool extended)
        {
            return string.Empty;
        }
    }
}