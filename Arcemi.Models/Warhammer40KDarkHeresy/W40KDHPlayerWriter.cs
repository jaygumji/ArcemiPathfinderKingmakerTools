using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    // OWL omits unused types. Allocate IDs together when several dictionaries gain their first entry.
    internal sealed class W40KDHPlayerWriter(byte[] source, OwlFieldRange library, int count,
        List<(int Start, int End, byte[] Value)> edits)
    {
        private readonly Dictionary<string, OwlWritableType> _types = new() {
            ["TypeInfo"] = new(15, [0, 1, 2]),
            ["FieldInfo"] = new(16, [0, 1]),
            ["SerializedTypeInfo"] = new(17, [0, 1]),
            ["Array"] = new(18, [])
        };
        private readonly List<byte[]> _definitions = new();
        private W40KDHOwlObjectWriter _objects;
        public W40KDHOwlObjectWriter Objects => _objects ??= new(_types, source);

        public void UseExisting(string name, ushort id, int fields)
        {
            _types.Add(name, new(id, Enumerable.Range(0, fields).Select(i => (byte)i).ToArray()));
        }

        public void Register(string name, ushort? id, bool external, params (string Name, string Type)[] fields)
        {
            int index = id ?? (count + _definitions.Count);
            if (index >= 32766) {
                throw new InvalidDataException("The OWL type library is full.");
            }
            UseExisting(name, (ushort)index, fields.Length);
            if (id.HasValue) {
                return;
            }
            var entries = fields.Select(f => Objects.Object("FieldInfo", W40KDHOwlWriter.EncodeString(f.Name),
                W40KDHOwlWriter.EncodeString(f.Type + ", mscorlib"))).ToArray();
            var info = Objects.Object("TypeInfo", W40KDHOwlWriter.EncodeString(external ? name : name.Split('.').Last()),
                Objects.List("Array", entries), [0, 0, (byte)(external ? 1 : 0)]);
            _definitions.Add(Objects.Object("SerializedTypeInfo", W40KDHOwlWriter.EncodeString(name + ", Code"), info));
        }

        public void StageLibrary()
        {
            if (_definitions.Count > 0) {
                Append(library, count, _definitions.Count, _definitions.SelectMany(d => d).ToArray());
            }
        }

        public int ReplaceField(OwlFieldRange range, byte[] payload)
        {
            byte[] length = W40KDHOwlWriter.Length(payload.Length);
            edits.Add((range.LengthOffset, range.End, [.. length, .. payload]));
            return length.Length + payload.Length - range.PrefixLength - range.Length;
        }

        public int ResizeField(OwlFieldRange range, int growth)
        {
            var size = W40KDHOwlWriter.Length(checked(range.Length + growth));
            edits.Add((range.LengthOffset, range.PayloadOffset, size));
            return growth + size.Length - range.PrefixLength;
        }

        public int Append(OwlFieldRange range, int count, int extra, byte[] data)
        {
            var payload = source.AsSpan(range.PayloadOffset, range.Length);
            if (payload.Length < 11 || payload[0] != 2 || BinaryPrimitives.ReadInt32LittleEndian(payload[7..]) != count) {
                throw new InvalidDataException("Unexpected OWL collection header.");
            }
            BinaryPrimitives.WriteInt32LittleEndian(payload[7..], checked(count + extra));
            edits.Add((range.End, range.End, data));
            return ResizeField(range, data.Length);
        }
    }
}
