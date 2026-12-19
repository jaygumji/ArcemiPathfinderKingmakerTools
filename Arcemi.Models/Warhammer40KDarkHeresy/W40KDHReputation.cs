using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHReputation(OwlFieldRange field, ushort? descriptionId)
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

        public int StageEdits(byte[] source, W40KDHPlayerWriter schema)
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
            if (additions.Count == 0) {
                return 0;
            }
            schema.Register(DescriptionType, descriptionId, false, ("Respect", "System.Int32"), ("Fear", "System.Int32"));
            var objects = schema.Objects;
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
            return schema.Append(field, _values.Values.Count(x => x.OriginalRespect.HasValue), additions.Count, stream.ToArray());

            void Patch(W40KDHOwlScalar<int> original, int value)
            {
                if (value == original.Value) return;
                var bytes = source.AsSpan(original.Offset, sizeof(int));
                if (BinaryPrimitives.ReadInt32LittleEndian(bytes) != original.Value) {
                    throw new InvalidDataException("The reputation value differs from the original player entry.");
                }
                BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            }
        }
    }
}
