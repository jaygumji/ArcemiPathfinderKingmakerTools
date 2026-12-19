using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models
{
    // One index per open save. History stores only touched records.
    public abstract partial class EtudeIndex
    {
        private IReadOnlyList<IBlueprintMetadataEntry> _catalog;
        private BlueprintProvider _provider;
        private readonly Dictionary<string, (string Display, string Internal)> _names = new(StringComparer.OrdinalIgnoreCase);
        private List<string> _saved = [];
        private List<string> _available;

        public abstract IEnumerable<string> Ids { get; }
        public abstract string State(string id);
        public abstract IReadOnlyList<string> Options(string id);
        protected abstract void WriteState(string id, string value);

        public void SetState(string id, string value)
        {
            if (!Options(id).Contains(value)) {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
            string previous = State(id);
            if (previous != value) {
                RememberOriginal(id);
                WriteState(id, value);
                Record(id, "Change state", () => WriteState(id, previous));
            }
        }

        public string Name(string id) => _names.TryGetValue(id, out var name) ? name.Display : _provider?.GetNameOrBlueprint(id) ?? id;
        public string InternalName(string id) => _names.TryGetValue(id, out var name) ? name.Internal :
            _provider != null && _provider.TryGet(id, out var entry) ? entry.Name.Original : null;

        public void Prepare(BlueprintProvider provider)
        {
            if (_provider == provider && _catalog == provider.Entries) {
                return;
            }
            _provider = provider;
            _catalog = provider.Entries;
            _names.Clear();
            _available = null;
            _saved = Sorted(Ids);
        }

        private List<string> Sorted(IEnumerable<string> ids)
        {
            return ids.Where(id => !string.IsNullOrEmpty(id)).OrderBy(id => {
                Remember(id);
                return Name(id);
            }, StringComparer.OrdinalIgnoreCase).ThenBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void Remember(string id)
        {
            if (_provider.TryGet(id, out var entry)) {
                _names[id] = (entry.DisplayName ?? id, entry.Name.Original);
            }
        }

        private int Compare(string left, string right)
        {
            int order = StringComparer.OrdinalIgnoreCase.Compare(Name(left), Name(right));
            return order != 0 ? order : StringComparer.OrdinalIgnoreCase.Compare(left, right);
        }

        protected void MembershipChanged(string id, bool present)
        {
            if (_provider == null || string.IsNullOrEmpty(id)) {
                return;
            }
            Remember(id);
            int i = _saved.BinarySearch(id, Comparer<string>.Create(Compare));
            if (present && i < 0) {
                _saved.Insert(~i, id);
            }
            else if (!present && i >= 0) {
                _saved.RemoveAt(i);
            }
            _available = null;
        }

        private List<string> Available()
        {
            if (_available == null) {
                var saved = _saved.ToHashSet(StringComparer.OrdinalIgnoreCase);
                _available = Sorted(_provider.GetEntries(BlueprintTypeId.Etude).Select(e => e.Id).Where(saved.Add));
            }
            return _available;
        }

        public ICollection<string> Search(string term = null, string state = null, string fact = null, bool available = false, IEnumerable<string> subset = null)
        {
            var ids = subset != null ? Sorted(subset) : available ? Available() : _saved;
            term = term?.Trim();
            if (string.IsNullOrEmpty(term) && string.IsNullOrEmpty(state) && string.IsNullOrEmpty(fact)) {
                return ids;
            }
            bool Matches(string text) => text?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
            bool searchState = !available && !string.IsNullOrEmpty(term) && EtudeStates.All.Any(Matches);
            var results = new List<string>();
            foreach (string id in ids) {
                if (!string.IsNullOrEmpty(state) && State(id) != state) {
                    continue;
                }
                if (!string.IsNullOrEmpty(fact) && this is IGameStateEtudes json) {
                    var facts = json.FactsById[id];
                    if (fact == "Missing" ? facts.Any() : !facts.Any(f => f.IsActive == (fact == "Active"))) {
                        continue;
                    }
                }
                if (string.IsNullOrEmpty(term) || Matches(id)
                    || (_names.TryGetValue(id, out var names) && (Matches(names.Display) || Matches(names.Internal)))
                    || (searchState && Matches(State(id)))) {
                    results.Add(id);
                }
            }
            return results;
        }
    }
}
