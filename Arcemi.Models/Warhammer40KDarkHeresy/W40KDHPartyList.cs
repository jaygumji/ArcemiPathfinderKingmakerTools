using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed record W40KDHPartyList(OwlFieldRange Field, ushort Type, string[] Ids)
    {
        internal const string ReferenceType = "Kingmaker.EntitySystem.Entities.UnitReference";
        private const int ReferenceSize = 45;

        public static W40KDHPartyList Read(ReadOnlySpan<byte> payload, OwlFieldRange field, ushort type)
        {
            int count = BinaryPrimitives.ReadInt32LittleEndian(payload[7..]);
            if (count < 1 || payload.Length != 11L + ReferenceSize * count) {
                return null;
            }
            var ids = new string[count];
            for (int i = 0; i < count; i++) {
                var item = payload.Slice(11 + ReferenceSize * i, ReferenceSize);
                if (item[0] != 2 || BinaryPrimitives.ReadUInt16LittleEndian(item[5..]) != type
                    || item[7..13] is not [0, 36, 12, 0, 1, 32]) {
                    return null;
                }
                ids[i] = Encoding.ASCII.GetString(item[13..]);
                if (!Guid.TryParseExact(ids[i], "N", out _)) {
                    return null;
                }
            }
            return ids.Distinct().Count() == count ? new(field, type, ids) : null;
        }

        public static byte[] EncodeState(string state) => [13, 0, 0, (byte)state.Length, .. Encoding.UTF8.GetBytes(state)];

        private int Offset(int index) => Field.PayloadOffset + 11 + ReferenceSize * index;

        public bool IsReferenced(byte[] source, string id, Dictionary<uint, List<int>> references)
        {
            int index = Array.IndexOf(Ids, id);
            return index >= 0 && references.ContainsKey(BinaryPrimitives.ReadUInt32LittleEndian(source.AsSpan(Offset(index) + 1)));
        }

        public int Stage(byte[] source, W40KDHPlayerWriter writer, IReadOnlyList<string> squad,
            List<(int Start, int End, byte[] Value)> edits)
        {
            if (Ids.SequenceEqual(squad)) {
                return 0;
            }
            writer.Register(ReferenceType, Type, false, ("m_UniqueId", "System.String"));
            using var output = new MemoryStream();
            output.Write(source.AsSpan(Field.PayloadOffset, 7));
            using var binary = new BinaryWriter(output);
            binary.Write(squad.Count);
            foreach (string id in squad) {
                int index = Array.IndexOf(Ids, id);
                if (index >= 0) {
                    output.Write(source.AsSpan(Offset(index), ReferenceSize));
                }
                else {
                    output.Write(writer.Objects.Object(ReferenceType, W40KDHOwlWriter.EncodeString(id)));
                }
            }
            var payload = output.ToArray();
            var prefix = W40KDHOwlWriter.Length(payload.Length);
            edits.Add((Field.LengthOffset, Field.End, [.. prefix, .. payload]));
            return payload.Length + prefix.Length - Field.Length - Field.PrefixLength;
        }
    }
}
