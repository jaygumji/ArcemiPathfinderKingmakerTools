using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHReputation(OwlFieldRange scene, OwlFieldRange field, OwlFieldRange library, int typeCount, ushort? descriptionId)
    {
        internal const string DescriptionType = "Kingmaker.Gameplay.Features.Reputation.ReputationDescription";
        internal const string DictionaryType = "System.Collections.Generic.Dictionary`2[[Kingmaker.Gameplay.Features.Reputation.FactionType";
        private static readonly Dictionary<string, string> Factions = new(StringComparer.Ordinal) {
            ["AstraMilitarum"] = "Astra Militarum",
            ["AdeptusMechanicus"] = "Adeptus Mechanicus",
            ["RulingCouncilOfNobles"] = "Ruling Council of Nobles",
            ["MinistorumAndRedemptionists"] = "Ministorum and Redemptionists"
        };

        internal sealed class Standing(string name, W40KDHOwlScalar<int>? respect = null, W40KDHOwlScalar<int>? fear = null)
        {
            public string Name => name;
            public W40KDHOwlScalar<int>? OriginalRespect => respect;
            public W40KDHOwlScalar<int>? OriginalFear => fear;
            public int Respect { get; set; } = respect?.Value ?? 0;
            public int Fear { get; set; } = fear?.Value ?? 0;
            private (int, int) _saved = (respect?.Value ?? 0, fear?.Value ?? 0);
            public bool HasChanges => (Respect, Fear) != _saved;
            public void AcceptChanges() => _saved = (Respect, Fear);
        }

        private readonly Dictionary<string, Standing> _values = new(StringComparer.Ordinal);
        public bool HasChanges => _values.Values.Any(value => value.HasChanges);

        public bool Add(string key, W40KDHOwlScalar<int> respect, W40KDHOwlScalar<int> fear)
        {
            if (string.IsNullOrWhiteSpace(key) || respect.Offset < field.PayloadOffset + 11 || fear.Offset + 4 > field.End
                || respect.Offset + 4 > fear.Offset) return false;
            if (key == "MinistrumAndRedemptionists") key = "MinistorumAndRedemptionists";
            return _values.TryAdd(key, new Standing(Factions.GetValueOrDefault(key, key), respect, fear));
        }

        public IEnumerable<Standing> GetStandings()
        {
            foreach (var (key, name) in Factions) {
                if (!_values.ContainsKey(key)) _values.Add(key, new Standing(name));
            }
            return _values.Values;
        }

        public void AcceptChanges()
        {
            foreach (var value in _values.Values) value.AcceptChanges();
        }

        public byte[] Write(byte[] source)
        {
            // All offsets refer to the original player entry, even on a second save.
            var additions = new List<string>();
            foreach (var (key, value) in _values) {
                if (value.OriginalRespect is { } respect && value.OriginalFear is { } fear) {
                    Patch(respect, value.Respect);
                    Patch(fear, value.Fear);
                }
                else if (value.Respect != 0 || value.Fear != 0) {
                    additions.Add(key);
                }
            }
            if (additions.Count == 0) return source;

            var edits = new List<(int Start, int End, byte[] Value)>();
            var types = new Dictionary<string, OwlWritableType> {
                // OWL v3 reserves these IDs for its own metadata.
                ["TypeInfo"] = new(15, new byte[] { 0, 1, 2 }),
                ["FieldInfo"] = new(16, new byte[] { 0, 1 }),
                ["SerializedTypeInfo"] = new(17, new byte[] { 0, 1 }),
                ["Array"] = new(18, Array.Empty<byte>()),
                [DescriptionType] = new(descriptionId ?? checked((ushort)typeCount), new byte[] { 0, 1 })
            };
            var objects = new W40KDHOwlObjectWriter(types, source);
            if (descriptionId is null) {
                if (typeCount >= 32766) throw new InvalidDataException("The OWL type library is full.");
                Append(library, typeCount, 1, CreateDescriptionSchema(objects));
            }

            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            foreach (var key in additions) {
                var value = _values[key];
                writer.Write((byte)2); // Dictionary tuple arity
                writer.Write((ushort)13); // Enum by name
                writer.Write((byte)0);
                writer.Write(key);
                writer.Write(objects.Object(DescriptionType, W40KDHOwlObjectWriter.Int32(value.Respect), W40KDHOwlObjectWriter.Int32(value.Fear)));
            }
            var growth = Append(field, _values.Values.Count(x => x.OriginalRespect.HasValue), additions.Count, stream.ToArray());
            edits.Add((scene.LengthOffset, scene.PayloadOffset, W40KDHOwlWriter.Length(checked(scene.Length + growth))));
            return W40KDHOwlWriter.ApplyEdits(source, edits);

            void Patch(W40KDHOwlScalar<int> original, int value)
            {
                if (value == original.Value) return;
                var bytes = source.AsSpan(original.Offset, sizeof(int));
                if (BinaryPrimitives.ReadInt32LittleEndian(bytes) != original.Value) {
                    throw new InvalidDataException("The reputation value differs from the original player entry.");
                }
                BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            }

            int Append(OwlFieldRange range, int count, int extra, byte[] data)
            {
                var payload = source.AsSpan(range.PayloadOffset, range.Length);
                if (payload.Length < 11 || payload[0] != 2 || BinaryPrimitives.ReadInt32LittleEndian(payload[7..]) != count) {
                    throw new InvalidDataException("Unexpected OWL collection header while adding faction reputation.");
                }
                BinaryPrimitives.WriteInt32LittleEndian(payload[7..], checked(count + extra));
                var size = W40KDHOwlWriter.Length(checked(range.Length + data.Length));
                edits.Add((range.LengthOffset, range.PayloadOffset, size));
                edits.Add((range.End, range.End, data));
                return data.Length + size.Length - range.PrefixLength;
            }
        }

        private static byte[] CreateDescriptionSchema(W40KDHOwlObjectWriter writer)
        {
            // Empty dictionaries omit the description type until the first standing is added.
            byte[] Field(string name) => writer.Object("FieldInfo", W40KDHOwlWriter.EncodeString(name),
                W40KDHOwlWriter.EncodeString("System.Int32, mscorlib"));
            var fields = writer.List("Array", Field("Respect"), Field("Fear"));
            var info = writer.Object("TypeInfo", W40KDHOwlWriter.EncodeString("ReputationDescription"), fields, new byte[3]);
            return writer.Object("SerializedTypeInfo", W40KDHOwlWriter.EncodeString(DescriptionType + ", Code"), info);
        }
    }
}
