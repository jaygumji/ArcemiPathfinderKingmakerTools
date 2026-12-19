using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed record OwlPartField(OwlFieldRange Field, OwlFieldRange Container, OwlFieldRange Parts, OwlFieldRange Nested = null);

    internal sealed class W40KDHUnitName
    {
        private string _saved;

        public W40KDHUnitName(string customName, bool canRename, bool isMainCharacter)
        {
            _saved = CustomName = customName;
            CanRename = canRename;
            IsMainCharacter = isMainCharacter;
        }

        public string CustomName { get; private set; }
        public bool CanRename { get; }
        public bool IsMainCharacter { get; }
        public bool HasChanged => CustomName != _saved;

        public void Set(string name)
        {
            if (!CanRename) throw new NotSupportedException();
            if (string.IsNullOrWhiteSpace(name)) {
                if (IsMainCharacter) return;
                name = null;
            }
            CustomName = name;
        }

        public void AcceptChanges() => _saved = CustomName;
    }

    internal static class W40KDHOwlNameWriter
    {
        public static byte[] Write(byte[] source, OwlFieldRange scene,
            IEnumerable<(W40KDHParsedUnitStats Unit, W40KDHUnitName Name)> names)
        {
            var replacements = new List<(OwlPartField Field, byte[] Value)>();
            foreach (var (unit, name) in names) {
                var field = unit.NameField;
                if (!source.AsSpan(field.Field.PayloadOffset, field.Field.Length).SequenceEqual(W40KDHOwlWriter.EncodeString(unit.CustomName))) {
                    throw new InvalidDataException("The OWL name field differs from the saved name.");
                }
                replacements.Add((field, W40KDHOwlWriter.EncodeString(name.CustomName)));
            }
            return WriteFields(source, scene, replacements);
        }

        internal static byte[] WriteFields(byte[] source, OwlFieldRange scene,
            IEnumerable<(OwlPartField Field, byte[] Value)> replacements)
        {
            var edits = new List<(int Start, int End, byte[] Value)>();
            int sceneGrowth = 0;
            foreach (var group in replacements.GroupBy(change => (change.Field.Container, change.Field.Parts))) {
                int growth = 0;
                foreach (var nested in group.GroupBy(change => change.Field.Nested)) {
                    int delta = 0;
                    foreach (var (location, payload) in nested) {
                        var field = location.Field;
                        delta = checked(delta + UpdateLength(field, payload.Length - field.Length));
                        edits.Add((field.PayloadOffset, field.End, payload));
                    }
                    growth = checked(growth + (nested.Key == null ? delta : UpdateLength(nested.Key, delta)));
                }
                growth = UpdateLength(group.Key.Container, growth);
                sceneGrowth = checked(sceneGrowth + UpdateLength(group.Key.Parts, growth));
            }
            UpdateLength(scene, sceneGrowth);

            return W40KDHOwlWriter.ApplyEdits(source, edits);

            int UpdateLength(OwlFieldRange field, int growth)
            {
                if (growth == 0) return 0;
                var prefix = W40KDHOwlWriter.Length(checked(field.Length + growth));
                edits.Add((field.LengthOffset, field.PayloadOffset, prefix));
                return checked(growth + prefix.Length - field.PrefixLength);
            }
        }
    }
}
