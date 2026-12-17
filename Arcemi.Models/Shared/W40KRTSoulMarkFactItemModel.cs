using Newtonsoft.Json.Linq;

namespace Arcemi.Models
{
    public class W40KRTSoulMarkFactItemModel : FactItemModel
    {
        public const string TypeRef = "Kingmaker.UnitLogic.SoulMark, Code";

        public W40KRTSoulMarkFactItemModel(ModelDataAccessor accessor) : base(accessor)
        {
        }

        public int Rank { get => A.Value<int>(); set => A.Value(value); }
        public ListAccessor<W40KRTSoulMarkSourceModel> Sources => A.List<W40KRTSoulMarkSourceModel>("m_Sources");

        public static new void Prepare(IReferences refs, JObject obj)
        {
            obj.Add("$type", TypeRef);
            FactItemModel.Prepare(refs, obj);
        }
    }

    public class W40KRTSoulMarkSourceModel : RefModel
    {
        public W40KRTSoulMarkSourceModel(ModelDataAccessor accessor) : base(accessor)
        {
        }

        public string DisplayName(IGameResourcesProvider res) => res.Blueprints.GetNameOrBlueprint(Blueprint);
        public string Blueprint { get => A.Value<string>("m_Blueprint"); set => A.Value(value, "m_Blueprint"); }
        public int PathRank { get => A.Value<int>("m_PathRank"); set => A.Value(value, "m_PathRank"); }
    }
}