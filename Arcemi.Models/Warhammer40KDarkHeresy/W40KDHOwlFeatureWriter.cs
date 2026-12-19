using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed record OwlFieldRange(int LengthOffset, int PayloadOffset, int Length)
    {
        public int End => checked(PayloadOffset + Length);
        public int PrefixLength => PayloadOffset - LengthOffset;
    }

    internal sealed record OwlRecordList(OwlFieldRange Container, OwlFieldRange List, int Count)
    {
        public int CountOffset => List.PayloadOffset + 7;
    }

    internal sealed class OwlListEdit
    {
        public byte[][] Additions { get; init; } = Array.Empty<byte[]>();
        public int Removed { get; set; }
        public List<(int Start, int End, byte[] Value)> Changes { get; } = new();

        public void Replace(OwlFieldRange field, byte[] value)
        {
            Changes.Add((field.LengthOffset, field.PayloadOffset, W40KDHOwlWriter.Length(value.Length)));
            Changes.Add((field.PayloadOffset, field.End, value));
        }
    }

    internal sealed record OwlWritableType(ushort Id, IReadOnlyList<byte> FieldIds);

    internal sealed class W40KDHOwlFeatureWriter : W40KDHOwlObjectWriter
    {
        internal static readonly IReadOnlyDictionary<string, string[]> Layout = new Dictionary<string, string[]> {
            ["Kingmaker.UnitLogic.Feature"] = new[] { "m_ComponentsData", "m_Components", "m_Sources", "m_ChildrenFacts",
                "UniqueId", "m_Blueprint", "IsActive", "ChildOf", "m_ParentContext", "m_Context", "Rank", "IsTemporary",
                "Param", "IgnorePrerequisites", "DisabledBecauseOfPrerequisites" },
            ["System.Collections.Generic.List`1[[Kingmaker.EntitySystem.EntityFactComponent"] = Array.Empty<string>(),
            ["Kingmaker.EntitySystem.EntityFactComponentDelegate`1+ComponentRuntime[[Kingmaker.EntitySystem.Entities.BaseUnitEntity"] =
                new[] { "SourceBlueprintComponentName" },
            ["Kingmaker.EntitySystem.EntityFactRef"] = new[] { "EntityId", "FactId" },
            ["Kingmaker.UnitLogic.Mechanics.MechanicsContext"] = new[] { "m_OwnerRef", "m_CasterRef", "m_FactRef", "m_Ability",
                "m_Source", "m_ClickedTarget", "Blueprint", "Direction", "DisableFx", "PropertiesConverter" },
            ["Kingmaker.EntitySystem.Entities.Base.EntityRef`1[[Kingmaker.EntitySystem.Entities.MechanicEntity"] = new[] { "Id" },
            ["Kingmaker.EntitySystem.EntityFactRef`1[[Kingmaker.UnitLogic.Mechanics.Facts.MechanicEntityFact"] = new[] { "EntityId", "FactId" },
            ["Kingmaker.UnitLogic.Mechanics.MechanicsContext+SourceInfo"] = new[] { "m_CasterRef", "m_FactRef", "ClickedTarget",
                "CastPosition", "Blueprint", "Ability" },
            ["Kingmaker.Utility.TargetWrapper"] = new[] { "EntityRef", "m_Point", "m_Orientation" },
            ["UnityEngine.Vector3"] = new[] { "x", "y", "z" },
            ["Kingmaker.UnitLogic.Levelup.Obsolete.Blueprints.Selection.FeatureParam"] = new[] { "Blueprint", "WeaponCategory", "StatType" },
        };

        internal const string AttributeType = "Kingmaker.UnitLogic.Progression.Features.Advancements.BlueprintAttributeAdvancement";
        internal const string SkillType = "Kingmaker.UnitLogic.Progression.Features.Advancements.BlueprintSkillAdvancement";
        internal const string SourceListType = "System.Collections.Generic.List`1[[Kingmaker.EntitySystem.EntityFactSource";
        internal const string SourceType = "Kingmaker.EntitySystem.EntityFactSource";
        internal const string EntityRefType = "Kingmaker.EntitySystem.Entities.Base.EntityRef";

        internal static bool SupportsSources(IReadOnlyDictionary<string, OwlWritableType> types) =>
            types?.ContainsKey(SourceListType) == true && types.ContainsKey(SourceType) && types.ContainsKey(EntityRefType);

        private static readonly byte[] Null = { 0 };

        public W40KDHOwlFeatureWriter(IReadOnlyDictionary<string, OwlWritableType> types, byte[] original)
            : base(types, original) { }

        public byte[] Create(string owner, string id, string blueprint, string component, int rank, int step, uint pathId)
        {
            return CreateFeature(owner, id, blueprint, step == 5 ? AttributeType : SkillType, component, rank, pathId);
        }

        internal const string FeatureBlueprintType = "Kingmaker.UnitLogic.Progression.Features.BlueprintFeature";

        internal byte[] CreateFeature(string owner, string id, string blueprint, string blueprintType, string component, int rank, uint? pathId = null, int pathRank = -1)
        {
            var blueprintObjectId = NextId();
            var blueprintObject = Object(blueprintType, blueprintObjectId, W40KDHOwlWriter.EncodeString(blueprint));
            var components = component is null ? List("System.Collections.Generic.List`1[[Kingmaker.EntitySystem.EntityFactComponent")
                : List("System.Collections.Generic.List`1[[Kingmaker.EntitySystem.EntityFactComponent",
                    Object("Kingmaker.EntitySystem.EntityFactComponentDelegate`1+ComponentRuntime[[Kingmaker.EntitySystem.Entities.BaseUnitEntity",
                        W40KDHOwlWriter.EncodeString(component)));
            var context = Context(owner, id, blueprintObjectId);
            var absentEnum = new byte[] { 13, 128, 0, 0 };
            var param = Object("Kingmaker.UnitLogic.Levelup.Obsolete.Blueprints.Selection.FeatureParam", Null, absentEnum, absentEnum);

            var sources = pathId.HasValue ? AdvancementSource(pathId.Value, rank, pathRank) : Null;
            return Object("Kingmaker.UnitLogic.Feature", Null, components, sources, Null, W40KDHOwlWriter.EncodeString(id), blueprintObject,
                Boolean(true), EmptyFactRef(), Null, context, Int32(rank), Boolean(false), param, Boolean(true), Boolean(false));
        }

        // Feature.SetSamePathSource copies only sources with a real path and both ranks.
        // Keep editor grants outside the level-up grid (including rank zero at character creation).
        internal byte[] AdvancementSource(uint pathId, int rank, int pathRank = -1) =>
            List(SourceListType, Object(SourceType, Object(EntityRefType, W40KDHOwlWriter.EncodeString(null)),
                EmptyFactRef(), W40KDHOwlWriter.EncodeString(null), new byte[] { 13, 128, 0, 0 },
                Reference(pathId), Reference(pathId), NullableInt32(pathRank), NullableInt32(rank)));

        private static byte[] NullableInt32(int value)
        {
            var bytes = new byte[] { 1, 4, 128, 0, 0, 0, 0 };
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(3), value);
            return bytes;
        }

        internal byte[] EmptyFactRef() =>
            Object("Kingmaker.EntitySystem.EntityFactRef", W40KDHOwlWriter.EncodeString(null), W40KDHOwlWriter.EncodeString(null));

        internal byte[] Context(string owner, string id, uint blueprintObjectId) =>
            Object("Kingmaker.UnitLogic.Mechanics.MechanicsContext",
                EntityRef(owner), EntityRef(owner), FactRef(owner, id), Null,
                Object("Kingmaker.UnitLogic.Mechanics.MechanicsContext+SourceInfo", EntityRef(null), FactRef(null, null), Null, Null, Null, Null),
                Object("Kingmaker.Utility.TargetWrapper", EntityRef(owner), Null, Null), Reference(blueprintObjectId),
                Object("UnityEngine.Vector3", new byte[] { 8, 0, 0, 0, 0, 0 }, new byte[] { 8, 0, 0, 0, 0, 0 },
                    new byte[] { 8, 0, 0, 0, 0, 0 }), Boolean(false), Null);

        public void Repair(byte[] source, OwlListEdit edit, W40KDHParsedProgressionSelection fact, uint pathId)
        {
            var rank = BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(fact.ActiveFactRankOffset.Value));
            edit.Replace(fact.MissingSource, AdvancementSource(pathId, rank));
        }

        public static byte[] Apply(byte[] source, OwlFieldRange scene, Dictionary<OwlRecordList, OwlListEdit> edits, OwlListEdit slots)
        {
            var changes = new List<(int Start, int End, byte[] Value)>();
            changes.AddRange(slots.Changes);
            var sceneGrowth = slots.Changes.Sum(change => change.Value.Length - (change.End - change.Start));
            foreach (var (records, edit) in edits) {
                var itemBytes = edit.Additions.SelectMany(item => item).ToArray();
                var growth = checked(itemBytes.Length + edit.Changes.Sum(change => change.Value.Length - (change.End - change.Start)));
                changes.AddRange(edit.Changes);
                var listLength = checked(records.List.Length + growth);
                var listPrefix = W40KDHOwlWriter.Length(listLength);
                var managerLength = checked(records.Container.Length + growth + listPrefix.Length - records.List.PrefixLength);
                var managerPrefix = W40KDHOwlWriter.Length(managerLength);
                sceneGrowth = checked(sceneGrowth + managerLength - records.Container.Length + managerPrefix.Length - records.Container.PrefixLength);

                changes.Add((records.Container.LengthOffset, records.Container.PayloadOffset, managerPrefix));
                changes.Add((records.List.LengthOffset, records.List.PayloadOffset, listPrefix));
                var count = new byte[sizeof(int)];
                BinaryPrimitives.WriteInt32LittleEndian(count, checked(records.Count + edit.Additions.Length - edit.Removed));
                changes.Add((records.CountOffset, records.CountOffset + sizeof(int), count));
                changes.Add((records.List.End, records.List.End, itemBytes));
            }
            changes.Add((scene.LengthOffset, scene.PayloadOffset, W40KDHOwlWriter.Length(checked(scene.Length + sceneGrowth))));

            return W40KDHOwlWriter.ApplyEdits(source, changes);
        }

        private byte[] EntityRef(string owner) =>
            Object("Kingmaker.EntitySystem.Entities.Base.EntityRef`1[[Kingmaker.EntitySystem.Entities.MechanicEntity", W40KDHOwlWriter.EncodeString(owner));

        private byte[] FactRef(string owner, string id) =>
            Object("Kingmaker.EntitySystem.EntityFactRef`1[[Kingmaker.UnitLogic.Mechanics.Facts.MechanicEntityFact", W40KDHOwlWriter.EncodeString(owner), W40KDHOwlWriter.EncodeString(id));
    }
}
