using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    internal sealed class W40KRTBlueprintNameReader : IDisposable
    {
        private const string LocalizedString = "Kingmaker.Localization.LocalizedString";
        private const string TypeIdAttribute = "Kingmaker.Blueprints.JsonSystem.Helpers.TypeIdAttribute";
        private readonly MetadataLoadContext _metadata;
        private readonly Dictionary<Guid, Type> _identifiedTypes = new();
        private readonly Dictionary<Type, Layout> _layouts = new();
        private readonly Dictionary<Type, FieldFormat> _formats = new();

        public W40KRTBlueprintNameReader(string managedFolder)
        {
            var files = Directory.GetFiles(managedFolder, "*.dll");
            _metadata = new MetadataLoadContext(new PathAssemblyResolver(files), "mscorlib");
            try {
                foreach (var name in new[] { "Code", "RogueTrader.GameCore", "RogueTrader.SharedTypes" }) {
                    var path = Path.Combine(managedFolder, name + ".dll");
                    if (!File.Exists(path)) continue;

                    foreach (var type in _metadata.LoadFromAssemblyPath(path).GetTypes()) {
                        var attribute = type.GetCustomAttributesData().FirstOrDefault(a => a.AttributeType.FullName == TypeIdAttribute);
                        if (attribute?.ConstructorArguments.FirstOrDefault().Value is string id && Guid.TryParse(id, out var guid)) {
                            _identifiedTypes.TryAdd(guid, type);
                        }
                    }
                }
            }
            catch {
                _metadata.Dispose();
                throw;
            }
        }

        public (string InlineKey, int SharedIndex)? ReadDisplayName(ReadOnlySpan<byte> record)
        {
            try {
                var reader = new PackedFields(record);
                var id = reader.ReadTypeId();
                if (!_identifiedTypes.TryGetValue(id, out var type)) return null;

                var layout = GetLayout(type);
                if (layout.DisplayNameIndex < 0) return null;
                for (var index = 0; index < layout.DisplayNameIndex; index++) {
                    SkipField(ref reader, layout.Fields[index], depth: 0);
                }
                var key = reader.ReadString();
                var shared = reader.ReadInt32();
                return (key.IsEmpty ? null : Encoding.UTF8.GetString(key), shared);
            }
            catch (Exception ex) when (ex is InvalidDataException or TypeLoadException or FileNotFoundException or NotSupportedException) {
                return null;
            }
        }

        public (string Direction, int Points, string InlineKey, int SharedIndex)? ReadSoulMarkShift(ReadOnlySpan<byte> record)
        {
            try {
                var reader = new PackedFields(record);
                if (!_identifiedTypes.TryGetValue(reader.ReadTypeId(), out var type)) return null;
                var layout = GetLayout(type);
                if (layout.ShiftIndex < 0) return null;
                for (int i = 0; i < layout.ShiftIndex; i++) {
                    SkipField(ref reader, layout.Fields[i], depth: 0);
                }

                // SoulMarkShift serializes Direction, Value, CheckByRank, Rank and Description.
                var direction = reader.ReadInt32() switch { 1 => "Faith", 2 => "Hope", 3 => "Corruption", _ => null };
                int points = reader.ReadInt32();
                if (direction is null || points <= 0) return null;
                reader.Skip(sizeof(bool) + sizeof(int));
                var key = reader.ReadString();
                return (direction, points, key.IsEmpty ? null : Encoding.UTF8.GetString(key), reader.ReadInt32());
            }
            catch (Exception ex) when (ex is InvalidDataException or TypeLoadException or FileNotFoundException or NotSupportedException) {
                return null;
            }
        }

        private Layout GetLayout(Type type)
        {
            if (_layouts.TryGetValue(type, out var layout)) return layout;

            var fields = GetSerializedFields(type);
            bool quest = type.FullName is "Kingmaker.Blueprints.Quests.BlueprintQuest" or "Kingmaker.Blueprints.Quests.BlueprintQuestObjective";
            var displayNameIndex = Array.FindIndex(fields, field =>
                field.FieldType.FullName == LocalizedString && (quest ? field.Name == "Title" : field.Name is "m_DisplayName" or "DisplayName"));
            var shiftIndex = Array.FindIndex(fields, field =>
                field.FieldType.FullName == "Kingmaker.UnitLogic.Alignments.SoulMarkShift" && field.Name == "SoulMarkShift");
            layout = new Layout(fields.Select(field => GetFormat(field.FieldType)).ToArray(), displayNameIndex, shiftIndex);
            _layouts.Add(type, layout);
            return layout;
        }

        private static FieldInfo[] GetSerializedFields(Type type)
        {
            var inherited = type.BaseType is null ? Array.Empty<FieldInfo>() : GetSerializedFields(type.BaseType);
            var declared = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(field => (field.IsPublic || HasAttribute(field, "UnityEngine.SerializeField"))
                    && (field.Attributes & (FieldAttributes)128) == 0 // NotSerialized
                    && !HasAttribute(field, "Newtonsoft.Json.JsonIgnoreAttribute")
                    && !HasAttribute(field, "Kingmaker.Blueprints.JsonSystem.Helpers.ExcludeFieldFromBuildAttribute")
                    && IsSerializedType(field.FieldType))
                .OrderBy(field => field.MetadataToken);
            return inherited.Concat(declared).ToArray();
        }

        private static bool IsSerializedType(Type type)
        {
            if (type.IsPrimitive || type.IsEnum || IsUnityObject(type) || GetPrimitiveFormat(type).Kind != FieldKind.Unsupported) return true;
            if (GetCollectionElement(type) is Type element) return GetCollectionElement(element) is null && IsSerializedType(element);
            if (type.FullName is "UnityEngine.Rect" or "UnityEngine.Vector3Int") return true;
            // Unity's serializable flag lives in the metadata attributes.
            return (type.Attributes & (TypeAttributes)8192) != 0 && type.Assembly.GetName().Name != "mscorlib";
        }

        private FieldFormat GetFormat(Type type)
        {
            if (_formats.TryGetValue(type, out var format)) return format;

            format = GetPrimitiveFormat(type);
            if (format.Kind == FieldKind.Unsupported) {
                if (IsUnityObject(type) || type.IsEnum) {
                    format = new FieldFormat(FieldKind.Fixed, 4);
                }
                else if (GetCollectionElement(type) is Type element) {
                    bool isPrimitiveCollection = type.IsArray
                        ? element.FullName is "System.Int32" or "System.UInt32" or "System.Single" or "System.Int64" or "System.UInt64"
                            or "System.String" or "System.Boolean" or "UnityEngine.Color" or "UnityEngine.Color32"
                            or "UnityEngine.Vector2" or "UnityEngine.Vector3" or "UnityEngine.Vector4" or "UnityEngine.Vector2Int"
                        : element.FullName is "System.String" or "System.Int32" or "UnityEngine.Color32" or "UnityEngine.Vector2Int";
                    if (isPrimitiveCollection || element.IsEnum || IsUnityObject(element)) {
                        var item = GetFormat(element);
                        format = new FieldFormat(item.Kind == FieldKind.Fixed ? FieldKind.FixedArray : FieldKind.StringArray, item.Size);
                    }
                    else {
                        format = new FieldFormat(FieldKind.ObjectArray, ObjectType: element, IsIdentified: IsIdentified(element));
                    }
                }
                else if (!type.IsPrimitive && type.FullName is not ("UnityEngine.Rect" or "UnityEngine.Vector3Int")) {
                    format = new FieldFormat(FieldKind.Object, ObjectType: type, IsIdentified: IsIdentified(type));
                }
            }
            _formats.Add(type, format);
            return format;
        }

        private static FieldFormat GetPrimitiveFormat(Type type) => type.FullName switch {
            "System.Boolean" => new(FieldKind.Fixed, 1),
            "System.Int32" or "System.UInt32" or "System.Single" or "UnityEngine.Color32" => new(FieldKind.Fixed, 4),
            "System.Int64" or "System.UInt64" or "System.Double" or "UnityEngine.Vector2" or "UnityEngine.Vector2Int" => new(FieldKind.Fixed, 8),
            "UnityEngine.Vector3" => new(FieldKind.Fixed, 12),
            "UnityEngine.Vector4" or "UnityEngine.Color" => new(FieldKind.Fixed, 16),
            "UnityEngine.UI.ColorBlock" => new(FieldKind.Fixed, 72),
            "System.String" => new(FieldKind.String),
            "UnityEngine.AnimationCurve" => new(FieldKind.FixedArray, 25),
            "UnityEngine.Gradient" => new(FieldKind.Gradient),
            _ => default,
        };

        private void SkipField(ref PackedFields reader, FieldFormat format, int depth)
        {
            switch (format.Kind) {
                case FieldKind.Fixed:
                    reader.Skip(format.Size);
                    break;
                case FieldKind.String:
                    reader.ReadString();
                    break;
                case FieldKind.FixedArray:
                    reader.SkipArray(format.Size);
                    break;
                case FieldKind.StringArray:
                    for (int count = reader.ReadCount(); count > 0; count--) reader.ReadString();
                    break;
                case FieldKind.Gradient:
                    reader.SkipArray(16);
                    reader.SkipArray(8);
                    reader.Skip(1);
                    break;
                case FieldKind.Object:
                    SkipObject(ref reader, format, depth);
                    break;
                case FieldKind.ObjectArray:
                    for (int count = reader.ReadCount(); count > 0; count--) SkipObject(ref reader, format, depth);
                    break;
                case FieldKind.Unsupported:
                    // The game's reflection serializer emits no bytes for unrecognized field types.
                    break;
            }
        }

        private void SkipObject(ref PackedFields reader, FieldFormat format, int depth)
        {
            if (depth >= 64) throw new InvalidDataException("Blueprint field nesting is too deep.");

            var type = format.ObjectType;
            if (format.IsIdentified) {
                var id = reader.ReadTypeId();
                if (id == Guid.Empty) return;
                if (!_identifiedTypes.TryGetValue(id, out type) || !format.ObjectType.IsAssignableFrom(type)) {
                    throw new InvalidDataException("Unknown serialized blueprint type.");
                }
            }
            foreach (var field in GetLayout(type).Fields) SkipField(ref reader, field, depth + 1);
        }

        private static bool HasAttribute(MemberInfo member, string name) =>
            member.GetCustomAttributesData().Any(attribute => attribute.AttributeType.FullName == name);

        private static Type GetCollectionElement(Type type) => type.IsArray ? type.GetElementType()
            : type.IsGenericType && type.GetGenericTypeDefinition().FullName == "System.Collections.Generic.List`1"
                ? type.GetGenericArguments()[0] : null;

        private static bool IsUnityObject(Type type) => HasBaseType(type, "UnityEngine.Object");

        private static bool IsIdentified(Type type) => HasBaseType(type, "Kingmaker.Blueprints.SimpleBlueprint")
            || HasBaseType(type, "Kingmaker.Blueprints.BlueprintComponent") || HasBaseType(type, "Kingmaker.ElementsSystem.Element");

        private static bool HasBaseType(Type type, string name)
        {
            while (type is not null) {
                if (type.FullName == name) return true;
                type = type.BaseType;
            }
            return false;
        }

        public void Dispose() => _metadata.Dispose();

        private sealed record Layout(FieldFormat[] Fields, int DisplayNameIndex, int ShiftIndex);
        private readonly record struct FieldFormat(FieldKind Kind, int Size = 0, Type ObjectType = null, bool IsIdentified = false);

        private enum FieldKind
        {
            Unsupported, Fixed, String, FixedArray, StringArray, Gradient, Object, ObjectArray
        }

        private ref struct PackedFields(ReadOnlySpan<byte> data)
        {
            private ReadOnlySpan<byte> _remaining = data;

            public Guid ReadTypeId() => new(Take(16));

            public int ReadInt32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));

            public int ReadCount()
            {
                var count = ReadInt32();
                if (count < 0 || count > 1_000_000) throw new InvalidDataException("Invalid blueprint array length.");
                return count;
            }

            public void Skip(int size) => Take(size);

            public void SkipArray(int size)
            {
                var count = ReadCount();
                if (count > _remaining.Length / size) throw new InvalidDataException("Blueprint array exceeds record bounds.");
                Skip(count * size);
            }

            public ReadOnlySpan<byte> ReadString()
            {
                int size = 0;
                for (int shift = 0; shift <= 28; shift += 7) {
                    var value = Take(1)[0];
                    if (shift == 28 && value > 7) break;
                    size |= (value & 127) << shift;
                    if (value < 128) return Take(size);
                }
                throw new InvalidDataException("Invalid blueprint string length.");
            }

            private ReadOnlySpan<byte> Take(int size)
            {
                if ((uint)size > (uint)_remaining.Length) throw new InvalidDataException("Blueprint field exceeds record bounds.");
                var value = _remaining[..size];
                _remaining = _remaining[size..];
                return value;
            }
        }
    }
}
