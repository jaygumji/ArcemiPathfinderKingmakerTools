using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;
using static Arcemi.Models.Kingmaker.KingmakerStoryIds;

namespace Arcemi.Models.Kingmaker
{
    internal sealed partial class KingmakerStoryGuide
    {
        private const string CruelJustice = "ecd482beede700b40816b50628711fa9";
        private const string Highborn = "8953c0a1bc9d2934391541ebc36575bf";
        private const string NoMansSlave = "f87c4488997ede74997659170d479f94";
        private const string SavingGrace = "be42d1d1ae7c0da42a46ece2bf56a236";
        private const string Equilibrium = "d00312dd185245d489b3b524f931dbc8";

        private sealed record StoryQuest(string Id, string Title, string FirstObjective, string Hint);

        // These are journal milestones, not a chain of hard prerequisites.
        private static readonly Dictionary<string, StoryQuest[]> PersonalQuests = new() {
            [AmiriFinalChoice] = [
                new("c0687b9a2feee6843ad1a857b8e9e44d", "Prove Your Worth", "0bef70cb8ac54ac40a4c5d3c35a27c26", "Help Amiri hunt Tuskgutter."),
                new("455e4905a0571d446a0ce4945958de6b", "Pariah", "e159809c41728bc4c955941366459095", "Meet Amiri at the tavern."),
                new("4791bb6e5a9213e44b0c75f68868a9f2", "Blood Calling", "ec0b96521dbbc6b4a8011af64d42491f", "Help Amiri discover Nilak’s fate."),
                new("e590be1b2a0d5844b8d4cad0a2d2174a", "Reforged Blade", "c225d8b12f264314780dd9b60d85c70f", "Meet Amiri at the tavern.")],
            [EkunQ2Done] = [
                new("b2b59f2919153724f9f5e5f541861502", "A Feast of Feasts", "f82aaef3ad2c20a4abc51b27fde2c79e", "Talk to Elina the innkeeper."),
                new("de78235a25a732649b3ddea8a81c6b1c", "Bury the Past", "8378ea9c9d70aa84d98e21e1caffe451", "Find Ekun.")],
            [HarrimQ3Done] = [
                new("1774674a853cff440859729108f34592", "Unwanted Legacy", "d278801f2b699774f919f79a0ccd1d5d", "Show Harrim the dwarven ruins."),
                new("2a20117047d10534788e92639359a8c2", "Unbreakable Metal", "e218a43d400eac142a90b6090ed48dc8", "Help the dwarves in trouble."),
                new("658c7632deae84541b2193924a778498", "The Unmaking", "5f035cc9e28b1174da92d16a66e233e6", "Travel to the Lost Dwarven Fortress.")],
            [JaethalQ3Done] = [
                new("c5054200cf18daf41b945134c74fe6b0", "Investigate My Death", "628257174dbe0f7469bbb23c4bc727d3", "Find the boar carcass near the Old Sycamore."),
                new("e0d8157867211884782660ca4fdeaec4", "Chase My Shadow", "ae380942714af8742aa474a0310e68e4", "Search for Urgathoa’s follower."),
                new("ce2dd4cf85c04c8428714054795342b2", "Reveal My Destiny", "2a0c34c1942247d4fac6122cf705f19d", "Meet the elves in their camp.")],
            [JubilostImmortalityGift] = [
                new("a0bdb35ea4e177a4abc9ed21713f1ecb", "The Price of Curiosity", "275dc84a2e7f6524195dde46781daa85", "Attend the debates."),
                new("b17ebb02aa9a5db4087f79bec1272ccc", "The Door to Nowhere", "fd030e7262d0eb94e8780db7a9b83193", "Bring Willas Gunderson’s book to Jubilost.")],
            [LinziFinalGood] = [
                new("93258cab70d22de4096ca5683d12e611", "Easier to Ask Forgiveness…", "1bfdd1f0ab7111042a49542d1a636f92", "Talk to Linzi at the tavern."),
                new("e08c90ac2496a994198aad0cbfa9091a", "Turncoats", "0f7439eb4d38b1b4190f70f46fef0545", "Find Eobald with Linzi in your party."),
                new("aeb9890bcbacf2a4a8b35e254d479d3e", "A Bard’s Calling", "f9f504b86443c7549a4f3bf4a5880740", "Take Linzi to the Rushlight Tournament.")],
            [NokNokHeroFinal] = [
                new("be6aa85a6a94f964eb6ce10243dab9d2", "Nok-Nok and the Trouble with Goblins", "b143255eec1a56a42b4c162782b75656", "Deal with the goblins at Oleg’s Trading Post."),
                new("4dd51ab08d3dbdc4ebee579ec9ee2303", "Nok-Nok and the Great Mother", "fbc9e2c813bbe104191dd169e0972766", "Talk to Nok-Nok."),
                new("93877a9416413744d97835be54ffa9a5", "Nok-Nok and the King’s Return", "7c66e37f4e1ef7d43859d043714e3898", "Visit the Goblin Clearing with Nok-Nok alone.")],
            [OctaviaStoryEnd] = [
                new("2af81ea3d93624e4b80f764d27c4d21c", "Hand of the Technic League", "31e3bc477dff1394cb3fb9b5e6a9359b", "Follow Kalannah’s trail."),
                new(CruelJustice, "Cruel Justice", "8edb5adc7a0c9ce43b1c6a3ac6801980", "Talk to the Technic League spy at the tavern."),
                new(Highborn, "Highborn at Heart", "7785a332f446ccc419fc857db433fbb9", "Talk to Octavia.")],
            [RegongarStoryEnd] = [
                new("2af81ea3d93624e4b80f764d27c4d21c", "Hand of the Technic League", "31e3bc477dff1394cb3fb9b5e6a9359b", "Follow Kalannah’s trail."),
                new(CruelJustice, "Cruel Justice", "8edb5adc7a0c9ce43b1c6a3ac6801980", "Talk to the Technic League spy at the tavern."),
                new(NoMansSlave, "No Man’s Slave", "9c9153884e7ad4d4e8cb8b42ec172bd5", "Talk to Regongar.")],
            [TristianStoryEnd] = [
                new("77e08a783810ebe4a98069fd559da82a", "Kingdom of the Cleansed", "7ce61cd0d83b55b478ae8546aa3725ab", "Look for the cult’s barker in the city."),
                new(SavingGrace, "Saving Grace", "76586d19494858146924476e4ce60389", "Talk to Tristian at the viewing point.")],
            [ValerieVerdict] = [
                new("148cc90845bafb64a8368ad320fa0b59", "Shelyn’s Chosen", "42b67d85a04ca0a4d9bd73f2248913cb", "Show Valerie the letter."),
                new("44edece41cc0ca34897f8534fd8e8d62", "Burning Bridges", "dbba326c529ad9047a5d2e8775d7d4e8", "Talk to the Storyteller."),
                new("9803b9cde6935db4d82dc40824eb1c73", "Judgment of the Gods", "bc6a43cf7f81f0f4182f0a8f73d31b51", "Talk to Valerie about the strange letter.")],
            [DLC1QuestFinalState] = [
                new("2d566cea439233447ae1fa7d0b3aa920", "Sorrowflow", "2d3ca6fb458a18e47b9b82b3c842fd3e", "Find Kaessi in the capital."),
                new("1db3e156cc8478d4e84924c052a210c3", "A Matter of Principle", "8bfaf896195a443409ba323d98ea12b7", "Take Kalikke to the Southern Barrens."),
                new(Equilibrium, "Equilibrium", "0a2bab4f3396d7a479368f829b495ab8", "Chase down the devil.")]
        };

        private string QuestState(string id) => quests?.Entries.FirstOrDefault(q => q.Blueprint == id)?.State;

        private List<IGameData> CompanionGuidance(string key, string outcome, bool resolved, bool cleared, IGameData choices)
        {
            var line = PersonalQuests[key];
            var journal = line.Select(q => quests?.Entries.FirstOrDefault(entry => entry.Blueprint == q.Id)).ToArray();
            int last = System.Array.FindLastIndex(journal, q => q?.State is "Started" or "Completed" or "Failed");
            var progress = new List<GameDataCheck>();
            var content = new List<IGameData> { Checklist("Current story", progress) };
            for (int i = 0; i <= last; i++) {
                string state = journal[i]?.State;
                progress.Add(new(line[i].Title, state ?? "Not recorded", state switch {
                    "Completed" => Complete, "Failed" => Failed, "Started" => Pending, _ => Neutral
                }));
            }
            if (resolved) {
                progress.Add(new("Saved choice", outcome, Complete));
            }
            bool past = cleared || Flag(Chapter6Finale).HasValue || Flag(Chapter7Finale).HasValue;
            if (past && !resolved) {
                content.Add(Recommendation("Review the ending", "A later story milestone is recorded without a matching personal choice. Check the epilogue conditions before editing."));
            }
            else if (resolved) {
                content.Add(Recommendation("Current outlook", outcome + ". Check the epilogue conditions for other choices that can change the result."));
            }
            else if (last >= 0 && journal[last].State == "Failed") {
                content.Add(Recommendation("Review " + line[last].Title, "The journal records a failure. Review the failed objectives under Quests before changing the ending.", GameDataMessageType.Warning));
            }
            else if (last == line.Length - 1 && journal[last].IsCompleted) {
                content.Add(Recommendation("Check the outcome", "The last listed quest is complete. No matching personal choice was found. Check the conversation history before editing."));
            }
            else {
                bool started = last >= 0 && journal[last].State == "Started";
                int next = started ? last : last + 1;
                var objectives = started ? journal[last].Objectives.Where(o => o.State == "Started" && !string.IsNullOrEmpty(o.Name) && o.Name != o.Blueprint)
                    .Select(o => o.Name).Distinct().ToArray() : [];
                var quest = line[next];
                string first = provider.TryGet(quest.FirstObjective, out var entry) && entry.DisplayName != entry.Name.Original
                    ? entry.DisplayName : quest.Hint;
                content.Add(Recommendation("What to do next · " + quest.Title, objectives.Length > 0
                    ? string.Join(" · ", objectives)
                    : started ? "Check the journal for a hand-in or a story event."
                    : $"When the quest starts, look for this objective. {first}"));
                if (started && next == line.Length - 1 && choices != null) {
                    content.Add(choices);
                    choices = null;
                }
            }
            if (progress.Count == 0) {
                progress.Add(new("Personal quests", "Not recorded", Neutral));
            }
            if (choices != null) {
                AddGuideSpoilers(content, "Dialogue choices", [choices]);
            }
            return content;
        }

        private IReadOnlyList<IGameData> TartukGuidance()
        {
            if (Flag(TartukCompanion).HasValue) {
                return [Recommendation("Recruitment recorded", "The companion flag is present. The epilogue also checks whether the kobold passage has already played.")];
            }
            bool asked = history.Seen("c06bf8b27a42c6749bc73339b37d8c86");
            string id = asked ? "ee23b5a4d2f986f4ca93c4a0b4c6e58d" : "1ead3c7027ef55847a21e3d33655289f";
            string hint = asked ? "Remind him of fighting the assassins together and invite him to join you."
                : "Ask Tartuk to help you as you once helped him.";
            return [Recommendation("Recruiting Tartuk", "If the conversation is available, choose the following reply. " + Answer("Tartuk", id, hint).Detail)];
        }
    }
}
