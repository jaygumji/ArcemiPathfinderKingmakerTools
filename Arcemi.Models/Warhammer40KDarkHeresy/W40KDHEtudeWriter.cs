using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static Arcemi.Models.Warhammer40KDarkHeresy.W40KDHOwlFeatureWriter;
using static Arcemi.Models.Warhammer40KDarkHeresy.W40KDHOwlWriter;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHEtudeWriter(IReadOnlyDictionary<string, OwlWritableType> schema, byte[] original,
        IEnumerable<byte[]> staged = null) : W40KDHOwlObjectWriter(schema, original, staged)
    {
        private const string FactType = "Kingmaker.AreaLogic.Etudes.Etude";
        private const string KeyType = "Kingmaker.Blueprints.BlueprintEtudeReference";
        private const string Components = "System.Collections.Generic.List`1[[Kingmaker.EntitySystem.EntityFactComponent";
        private const string FactRef = "Kingmaker.EntitySystem.EntityFactRef";
        internal static readonly Dictionary<string, string[]> Layout = new() {
            [FactType] = ["m_ComponentsData", "m_Components", "m_Sources", "m_ChildrenFacts", "UniqueId", "m_Blueprint",
                "IsActive", "ChildOf", "IsCompleted", "CompletionInProgress", "ActivationTime", "IsPaused"],
            [KeyType] = ["Guid"],
            [EtudeRelationships.EtudeType] = ["Guid"],
            [Components] = [],
            [SourceListType] = [],
            [SourceType] = ["m_EntityRef", "m_FactRef", "m_ComponentId", "m_UnitCondition",
                "m_Blueprint", "m_PathFeatureSource", "m_PathRank", "m_FeatureRank"],
            [EntityRefType] = ["Id"],
            [FactRef] = ["EntityId", "FactId"],
            ["System.TimeSpan"] = ["Ticks"]
        };

        internal byte[] Entry(string id, string state)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write((byte)2);
            writer.Write(Object(KeyType, EncodeString(id)));
            writer.Write((ushort)13);
            writer.Write((byte)0);
            writer.Write(state);
            return stream.ToArray();
        }

        internal byte[] Fact(EtudeIndex.LiveFact fact, string owner, bool pending)
        {
            byte[] none = [0];
            byte[] empty = EncodeString(null);
            byte[] Boolean(bool value) => [11, 0, (byte)(value ? 1 : 0)];
            byte[] source = Object(SourceType, Object(EntityRefType, empty),
                Object(FactRef, EncodeString(owner), EncodeString(fact.ParentKey)), empty, [13, 128, 0, 0],
                none, none, none, none);
            return Object(FactType, none, List(Components), List(SourceListType, source), none,
                EncodeString(fact.Key), Object(EtudeRelationships.EtudeType, EncodeString(fact.Id)),
                Boolean(fact.Active), Object(FactRef, empty, empty), Boolean(false), Boolean(pending),
                Object("System.TimeSpan", new byte[] { 6, 0, 0, 0, 0, 0, 0, 0, 0, 0 }), Boolean(false));
        }
    }
}
