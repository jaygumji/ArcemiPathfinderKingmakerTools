using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal static class W40KDHOwlWriter
    {
        internal static byte[] ApplyEdits(byte[] source, List<(int Start, int End, byte[] Value)> changes)
        {
            using var output = new MemoryStream();
            var position = 0;
            foreach (var change in changes.OrderBy(change => change.Start)) {
                if (change.Start < position) throw new InvalidDataException("Overlapping OWL edits.");
                output.Write(source.AsSpan(position, change.Start - position));
                output.Write(change.Value);
                position = change.End;
            }
            output.Write(source.AsSpan(position));
            return output.ToArray();
        }

        internal static byte[] EncodeString(string value)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Encoding.UTF8);
            writer.Write((ushort)12);
            writer.Write(value is not null);
            if (value is not null) writer.Write(value);
            return stream.ToArray();
        }

        internal static byte[] Length(int length)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write7BitEncodedInt(length);
            return stream.ToArray();
        }
    }
}
