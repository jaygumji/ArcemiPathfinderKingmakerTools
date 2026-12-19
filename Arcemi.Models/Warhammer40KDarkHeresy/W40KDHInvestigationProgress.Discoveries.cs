using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed partial class W40KDHInvestigationProgress
    {
        internal sealed record Discovery(string Id, int Revision, bool Study, string[] Additions, string Blocker);

        internal Discovery PreviewDiscovery(string id)
        {
            var layout = Current.Layout;
            string type = _catalogue.EvidenceType(id);
            bool study = type == "BlueprintClueStudy";
            Discovery Blocked(string reason) => new(id, _revision, study, [], reason);
            bool Open(string key) => Owner(key) is string owner && layout.Cases.ContainsKey(owner)
                && _cases.Any(c => c.Blueprint == owner && c.Status == "Opened");
            if (!Open(id)) {
                return Blocked("An open case with a verified save layout is required.");
            }
            string[] targets = [id];
            if (study) {
                var rule = _catalogue.Rule(id);
                if (rule == null) {
                    return Blocked("The study conditions or rewards could not be verified.");
                }
                if (_studies == null || layout.Studies == null || Current.UnlockedStudies == null) {
                    return Blocked("The study records could not be verified.");
                }
                if (_studies.Contains(id)) {
                    return Blocked("This study has already been recorded.");
                }
                if (!Current.UnlockedStudies.Contains(id) || !layout.Unlocked.ContainsKey(id)) {
                    return Blocked("The save has no verified unlock record for this study.");
                }
                if (!_catalogue.Studies(Owner(id)).Any(s => s.Id == id && Visible(s.Clue))) {
                    return Blocked("The study needs a visible clue.");
                }
                targets = rule.Rewards;
            }
            var additions = new List<string>();
            foreach (string key in targets.Distinct()) {
                string kind = _catalogue.EvidenceType(key);
                bool clue = kind == "BlueprintClue";
                if (!Guid.TryParseExact(key, "N", out _) || !clue && kind != "BlueprintClueAddendum"
                    || !Open(key) || _catalogue.PossibleConclusions(key) == null) {
                    return Blocked("An evidence item or its case could not be verified.");
                }
                if (Evidence.FirstOrDefault(e => e.Blueprint == key) is { } existing) {
                    if (study && existing.Status is "Found" or "Observed") {
                        continue;
                    }
                    return Blocked("This record already exists. Review it in Evidence.");
                }
                if ((clue ? layout.Clues : layout.Notes) == null || layout.AreaReference == 0 || layout.Area == null) {
                    return Blocked("The evidence collection or saved area could not be verified.");
                }
                additions.Add(key);
            }
            return new(id, _revision, study, additions.ToArray(), null);
        }

        internal bool CanDiscover(Discovery plan)
        {
            if (plan.Blocker != null || plan.Revision != _revision) {
                return false;
            }
            var current = PreviewDiscovery(plan.Id);
            return current.Blocker == null && current.Study == plan.Study && current.Additions.SequenceEqual(plan.Additions);
        }

        internal bool Discover(Discovery plan)
        {
            if (!CanDiscover(plan)) {
                return false;
            }
            if (plan.Study) {
                _studies.Add(plan.Id);
            }
            foreach (string key in plan.Additions) {
                var entries = _catalogue.EvidenceType(key) == "BlueprintClue" ? _clues : _notes;
                entries.Add(new(key, "Found", null, null, null, false, plan.Study ? plan.Id : null, Current.Layout.Area));
            }
            _revision++;
            return true;
        }

        private int StageDiscoveries(W40KDHPlayerWriter writer)
        {
            var layout = Current.Layout;
            int growth = Append(_clues, _original.Clues?.Count ?? 0, layout.Clues, true)
                + Append(_notes, _original.Addendums?.Count ?? 0, layout.Notes, false);
            if (_studies != null && _studies.Count > _original.Studies.Count) {
                var added = _studies.Except(_original.Studies).ToArray();
                var refs = added.SelectMany(id => W40KDHOwlObjectWriter.Reference(layout.Unlocked[id])).ToArray();
                growth += writer.Append(layout.Studies, _original.Studies.Count, added.Length, refs);
            }
            return growth;

            int Append(List<W40KDHInvestigationEntry> entries, int count, W40KDHInvestigationLayout.EvidenceSlot slot, bool clue)
            {
                if (entries == null || entries.Count == count) {
                    return 0;
                }
                writer.UseExisting(slot.Key, slot.KeyType, 1);
                writer.UseExisting(slot.State, slot.StateType, clue ? 5 : 4);
                using var buffer = new MemoryStream();
                foreach (var entry in entries.Skip(count)) {
                    buffer.WriteByte(2);
                    buffer.Write(writer.Objects.Object(slot.Key, W40KDHOwlWriter.EncodeString(entry.Blueprint)));
                    var fields = new List<byte[]> {
                        W40KDHOwlObjectWriter.Boolean(false),
                        entry.Source == null ? [0] : W40KDHOwlObjectWriter.Reference(layout.Unlocked[entry.Source]),
                        W40KDHOwlObjectWriter.Reference(layout.AreaReference),
                        W40KDHOwlObjectWriter.Boolean(true)
                    };
                    if (clue) {
                        fields.Add(W40KDHOwlObjectWriter.Boolean(false));
                    }
                    buffer.Write(writer.Objects.Object(slot.State, fields.ToArray()));
                }
                return writer.Append(slot.Range, count, entries.Count - count, buffer.ToArray());
            }
        }

        internal bool HasDiscoveries => _clues?.Count != _original.Clues?.Count || _notes?.Count != _original.Addendums?.Count
            || _studies?.Count != _original.Studies?.Count;

        internal bool MatchesDiscoveries(W40KDHInvestigations saved)
        {
            return saved != null && Matches(_clues, saved.Clues) && Matches(_notes, saved.Addendums)
                && (_studies == null ? saved.Studies == null : saved.Studies != null && _studies.SetEquals(saved.Studies));

            static bool Matches(List<W40KDHInvestigationEntry> expected, IReadOnlyList<W40KDHInvestigationEntry> actual)
            {
                return expected?.Count == actual?.Count && (expected == null || expected.Zip(actual).All(p =>
                    p.First.Blueprint == p.Second.Blueprint && p.First.Hidden == p.Second.Hidden && p.First.Status == p.Second.Status
                    && p.First.Source == p.Second.Source && p.First.PlaceOfIssue == p.Second.PlaceOfIssue));
            }
        }
    }
}
