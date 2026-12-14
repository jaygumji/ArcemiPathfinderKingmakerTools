using System;
using System.Collections.Generic;
using System.IO;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed record OwlNameField(OwlFieldRange Name, OwlFieldRange Container, OwlFieldRange Parts);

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
            var edits = new List<(int Start, int End, byte[] Value)>();
            var sceneGrowth = 0;
            foreach (var (unit, name) in names) {
                var field = unit.NameField;
                if (!source.AsSpan(field.Name.PayloadOffset, field.Name.Length).SequenceEqual(W40KDHOwlWriter.EncodeString(unit.CustomName))) {
                    throw new InvalidDataException("The OWL name field differs from the saved name.");
                }
                var payload = W40KDHOwlWriter.EncodeString(name.CustomName);
                var growth = UpdateLength(field.Name, payload.Length - field.Name.Length);
                edits.Add((field.Name.PayloadOffset, field.Name.End, payload));
                growth = UpdateLength(field.Container, growth);
                sceneGrowth = checked(sceneGrowth + UpdateLength(field.Parts, growth));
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
