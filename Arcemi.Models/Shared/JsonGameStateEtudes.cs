using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models
{
    internal sealed class JsonGameStateEtudes(
        EtudesSystemModel model,
        string factType,
        Action<IReferences, JObject> prepareFact) : IGameStateEtudes
    {
        public JsonGameStateEtudes(EtudesSystemModel model)
            : this(model, EtudeFactItemModel.TypeRef, EtudeFactItemModel.Prepare)
        {
        }

        public IEnumerable<KeyValuePairModel<string>> Entries => model.EtudesData;
        public IEnumerable<EtudeFactItemModel> Facts => FactItems.OfType<EtudeFactItemModel>();

        private ListAccessor<FactItemModel> FactItems => model.Facts.GetAccessor().List("m_Facts",
            accessor => accessor.TypeValue() == factType ? new EtudeFactItemModel(accessor) : FactItemModel.Factory(accessor),
            createIfNull: true);

        public KeyValuePairModel<string> AddEntry(string blueprint)
        {
            var entry = model.EtudesData.Add();
            entry.Key = blueprint;
            entry.Value = EtudeStates.Started;
            return entry;
        }

        public EtudeFactItemModel AddFact(string blueprint, EtudeFactItemModel source = null)
        {
            var fact = (EtudeFactItemModel)FactItems.Add((refs, obj) => {
                prepareFact(refs, obj);
                if (source != null) {
                    obj["SourceFact"] = refs.CreateReference(obj, source.Id);
                }
            });
            fact.Blueprint = blueprint;
            return fact;
        }

        public void Remove(KeyValuePairModel<string> entry, EtudeFactItemModel fact)
        {
            model.EtudesData.Remove(entry);
            if (fact is not null) FactItems.Remove(fact);
        }
    }
}
