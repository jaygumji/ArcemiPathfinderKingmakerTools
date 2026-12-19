using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHFlagLayout
    {
        private const int HeaderSize = 11;
        private const int RecordSize = 52;
        private const int ValueOffset = RecordSize - sizeof(int);
        private readonly OwlFieldRange _manager;
        private readonly OwlFieldRange _dictionary;
        private readonly ushort _type;
        private readonly HashSet<string> _shared = new(StringComparer.OrdinalIgnoreCase);

        private W40KDHFlagLayout(OwlFieldRange manager, OwlFieldRange dictionary, ushort type)
        {
            _manager = manager;
            _dictionary = dictionary;
            _type = type;
        }

        public bool CanRemove(string id) => !_shared.Contains(id);

        public static W40KDHFlagLayout Read(byte[] source, OwlFieldRange manager, OwlFieldRange dictionary,
            ushort type, IReadOnlyDictionary<string, W40KDHOwlScalar<int>> original)
        {
            // Accept only a directly embedded dictionary of inline blueprint keys and Int32 values.
            if (manager.PayloadOffset < 0 || manager.End > source.Length || manager.Length < 7
                || dictionary.LengthOffset < manager.PayloadOffset + 7 || dictionary.End > manager.End
                || dictionary.Length != HeaderSize + RecordSize * (long)original.Count
                || source[manager.PayloadOffset] != 2 || source[dictionary.PayloadOffset] != 2
                || BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(dictionary.PayloadOffset + 7)) != original.Count) {
                return null;
            }
            var keys = new Dictionary<uint, string>();
            int position = dictionary.PayloadOffset + HeaderSize;
            foreach (var (id, scalar) in original) {
                var record = source.AsSpan(position, RecordSize);
                if (scalar.Offset != position + ValueOffset || !Guid.TryParseExact(id, "N", out _)
                    || record[0] != 2 || record[1] != 2 || !keys.TryAdd(BinaryPrimitives.ReadUInt32LittleEndian(record[2..]), id)
                    || BinaryPrimitives.ReadUInt16LittleEndian(record[6..]) != type
                    || !record[8..14].SequenceEqual(new byte[] { 0, 36, 12, 0, 1, 32 })
                    || !record[14..46].SequenceEqual(Encoding.ASCII.GetBytes(id))
                    || record[46] != 4 || record[47] != 0
                    || BinaryPrimitives.ReadInt32LittleEndian(record[ValueOffset..]) != scalar.Value) {
                    return null;
                }
                position += RecordSize;
            }
            var layout = new W40KDHFlagLayout(manager, dictionary, type);
            // Conservatively retain any key with a possible external OWL object reference.
            for (int i = 0; i <= source.Length - 5; i++) {
                if (source[i] == 1 && keys.TryGetValue(BinaryPrimitives.ReadUInt32LittleEndian(source.AsSpan(i + 1)), out string id)) {
                    layout._shared.Add(id);
                }
            }
            return layout;
        }

        public int Stage(byte[] source, List<(int Start, int End, byte[] Value)> edits,
            IReadOnlyDictionary<string, W40KDHOwlScalar<int>> original, IReadOnlyDictionary<string, int?> changes)
        {
            W40KDHOwlObjectWriter writer = null;
            int delta = 0;
            foreach (var (id, value) in changes) {
                if (original.TryGetValue(id, out var scalar)) {
                    if (value == null) {
                        if (!CanRemove(id)) {
                            throw new InvalidDataException("A shared OWL flag cannot be removed.");
                        }
                        edits.Add((scalar.Offset - ValueOffset, scalar.Offset + sizeof(int), []));
                        delta--;
                    }
                    continue;
                }
                writer ??= new W40KDHOwlObjectWriter(new Dictionary<string, OwlWritableType> {
                    [W40KDHOwlTraversal.FlagBlueprint] = new(_type, [0])
                }, source, edits.Select(e => e.Value));
                byte[] key = writer.Object(W40KDHOwlTraversal.FlagBlueprint, W40KDHOwlWriter.EncodeString(id));
                edits.Add((_dictionary.End, _dictionary.End, [2, .. key, .. W40KDHOwlObjectWriter.Int32(value.Value)]));
                delta++;
            }
            if (delta == 0) {
                return 0;
            }
            BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(_dictionary.PayloadOffset + 7), original.Count + delta);
            return Resize(_manager, Resize(_dictionary, checked(delta * RecordSize)));

            int Resize(OwlFieldRange field, int growth)
            {
                byte[] prefix = W40KDHOwlWriter.Length(checked(field.Length + growth));
                edits.Add((field.LengthOffset, field.PayloadOffset, prefix));
                return growth + prefix.Length - field.PrefixLength;
            }
        }
    }
}
