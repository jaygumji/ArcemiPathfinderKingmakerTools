using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed partial class W40KDHInvestigationProgress
    {
        internal bool CanRecord(W40KDHInvestigationEntry item, string question, string answer)
        {
            return item != null && _cases.Contains(item) && Current.Layout.Decisions.ContainsKey(item.Blueprint)
                && CaseBlocker(item.Blueprint) == null && _catalogue.Options(item.Blueprint).Contains(question)
                && (answer == null || _catalogue.Options(question).Contains(answer))
                && (item.Status != "Closed" || item.Question != question || item.Answer != answer);
        }

        internal bool Record(W40KDHInvestigationEntry item, string question, string answer)
        {
            if (!CanRecord(item, question, answer)) {
                return false;
            }
            _cases[_cases.IndexOf(item)] = new(item.Blueprint, "Closed", question, answer, item.Correct, null);
            _revision++;
            return true;
        }

        internal bool DecisionsChanged => !_cases.SequenceEqual(_original.Cases);
        internal bool MatchesDecisions(W40KDHInvestigations saved) => saved?.Cases != null && _cases.SequenceEqual(saved.Cases);

        private int StageDecisions(W40KDHPlayerWriter writer)
        {
            var layout = Current.Layout;
            int growth = 0;
            var registered = new HashSet<string>();
            foreach (var (before, after) in _original.Cases.Zip(_cases)) {
                if (before.Question == after.Question && before.Answer == after.Answer) {
                    continue;
                }
                var slot = layout.Decisions[after.Blueprint];
                if (before.Question != after.Question) {
                    growth += Replace(slot.Question, W40KDHInvestigationLayout.Question, layout.QuestionType, after.Question);
                }
                if (before.Answer != after.Answer) {
                    growth += Replace(slot.Answer, W40KDHInvestigationLayout.Answer, layout.AnswerType, after.Answer);
                }
            }
            return growth == 0 ? 0 : writer.ResizeField(layout.CaseDictionary, growth);

            int Replace(OwlFieldRange field, string type, ushort? typeId, string value)
            {
                if (value == null) {
                    return writer.ReplaceField(field, [0]);
                }
                if (registered.Add(type)) {
                    writer.Register(type, typeId, true, ("Guid", "System.String"));
                }
                return writer.ReplaceField(field, writer.Objects.Object(type, W40KDHOwlWriter.EncodeString(value)));
            }
        }
    }
}
