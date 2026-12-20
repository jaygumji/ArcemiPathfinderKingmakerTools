using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal static class W40KDHCompanionGuide
    {
        private const string Chorda = "e6ccb25326154883a278ff7ad3b2c5e7";
        private const string CoggFirstMeeting = "e4ece35d26244b7ab0120667e3788337";
        private const string CoggCommand = "2b0b14a80d0a407bbfa9096552e1bd30";
        private const string Ritual = "12810a3913f14de7a5969d6ba426fb32";
        private const string LaarthyrMeeting = "d5333e5058ea42359886fb0230b70d67";
        private const string Arrangement = "3eae414102924fd1ad7d2c13501ec981";

        private sealed record Answer(string List, string Id, string Text);
        private sealed record Milestone(string Group, string Id, string Label, params Answer[] Answers);
        private sealed record Companion(string Name, string Unit, string RomanceGroup, Milestone[] Milestones);

        private const string WantsCorsair = "34521a3336044604a8f34d6c705fb3a3";

        internal static IReadOnlySet<string> MetCompanions(W40KDHPlayerData player)
        {
            var dialogs = player.Story?.FirstOrDefault(group => group.Name == "Dialogs")?.Values;
            return Companions.Where(c => c.Milestones.Any(m => m.Group == "Dialogs"
                && dialogs?.GetValueOrDefault(m.Id) == "Shown")).Select(c => c.Unit).ToHashSet();
        }

        public static IGameDataObject Create(W40KDHPlayerData player, W40KDHPartyData party, BlueprintProvider provider,
            W40KDHFlags flags = null, EtudeIndex etudes = null, W40KDHRoster roster = null,
            W40KDHInvestigationProgress progress = null)
        {
            return Object("Companions", [Tabs(() => Pages(player, party, provider, flags, etudes, roster, progress?.Current ?? player.Investigations))]);
        }

        private static IReadOnlyList<IGameDataObject> Pages(W40KDHPlayerData player, W40KDHPartyData party,
            BlueprintProvider provider, W40KDHFlags flags, EtudeIndex etudes,
            W40KDHRoster roster, W40KDHInvestigations investigations)
        {
            var groups = player.Story.ToDictionary(g => g.Name, g => g.Values);
            groups["Quests"] = player.Quests?.ToLookup(q => q.Blueprint).ToDictionary(g => g.Key, g => g.First().State);
            groups["Objectives"] = player.Quests?.SelectMany(q => q.Objectives).ToLookup(o => o.Blueprint)
                .ToDictionary(g => g.Key, g => g.First().State);
            string Etude(string id) => etudes != null ? etudes.State(id) : groups.GetValueOrDefault("Etudes")?.GetValueOrDefault(id);
            bool Reached(string id) => Etude(id) is "Started" or "Completed" or "PreCompleted";
            bool Shown(string id) => groups.GetValueOrDefault("Answer lists")?.GetValueOrDefault(id) == "Shown";
            var studies = new List<(string Unit, string Case, string Clue)>();
            if (provider is W40KDHBlueprintProvider { Cases: { } catalogue } && investigations?.Cases != null) {
                foreach (var item in investigations.Cases.Where(c => c.Status == "Opened" && c.Blueprint != null)) {
                    foreach (var study in W40KDHGuideProgress.PendingStudies(investigations, catalogue, item.Blueprint)) {
                        if (study.Companion != null && catalogue.Rule(study.Id) != null) {
                            studies.Add((study.Companion, item.Blueprint, study.Clue));
                        }
                    }
                }
            }
            var overview = new List<GameDataCheck>();
            var active = new List<IGameDataObject>();
            var others = new List<GameDataBrowserEntry>();
            foreach (var companion in Companions) {
                var unit = party.Units.FirstOrDefault(u => u.UnitBlueprint == companion.Unit);
                string membership = unit == null ? null : roster?.State(unit) ?? unit.CompanionState;
                bool recruited = membership is "InParty" or "InPartyDetached" or "Remote";
                var recorded = new List<GameDataCheck>();
                var pending = new List<GameDataCheck>();
                var choices = new List<GameDataCheck>();
                var current = new List<GameDataCheck>();
                var history = new List<GameDataCheck>();
                var answers = groups.GetValueOrDefault("Selected answers");
                foreach (var milestone in companion.Milestones) {
                    var values = groups.GetValueOrDefault(milestone.Group);
                    string value = milestone.Group switch {
                        "Etudes" when etudes != null => etudes.State(milestone.Id),
                        "Flags" when flags != null => flags.Current(milestone.Id)?.ToString(),
                        _ => values?.GetValueOrDefault(milestone.Id)
                    };
                    foreach (var answer in milestone.Answers) {
                        bool selected = answers?.ContainsKey(answer.Id) == true;
                        if (!selected && !provider.TryGet(answer.Id, out _)) {
                            continue;
                        }
                        bool relevant = membership != "ExCompanion" && Shown(answer.List)
                            && value is not ("Started" or "Completed" or "PreCompleted" or "Shown")
                            && (answer.List switch {
                                Chorda => recruited && answers?.ContainsKey("d5d49fc7465e4f57ac19b61078a70860") != true
                                    && answers?.ContainsKey("be2a3e8b6d1947d6b7842bb7c8bcc397") != true,
                                Ritual => !RitualResolved(Reached),
                                Arrangement => !recruited && Etude(WantsCorsair) == "Started",
                                _ => !recruited
                            });
                        var target = selected ? history : relevant ? current : choices;
                        target.Add(new(answer.Text, answers == null ? "Unavailable" : selected ? "Selected" : "Not recorded",
                            selected ? GameDataCheckState.Complete : GameDataCheckState.Neutral, milestone.Label));
                    }
                    if (value is null && !provider.TryGet(milestone.Id, out _)) {
                        continue;
                    }
                    var state = value switch {
                        "Completed" or "PreCompleted" or "Shown" => GameDataCheckState.Complete,
                        "Failed" => GameDataCheckState.Failed,
                        "Started" => GameDataCheckState.Pending,
                        _ => GameDataCheckState.Neutral
                    };
                    bool seen = value != null && value is not ("Unknown" or "None" or "PreStarted");
                    string status = value ?? (values == null ? "Unavailable" : "Not recorded");
                    (seen ? recorded : pending).Add(new GameDataCheck(milestone.Label, status, state, milestone.Group));
                }

                string statusText = membership != null ? new W40KDHCompanionModel(unit, roster).State : "No roster entry";
                var content = new List<IGameData>();
                if (membership != "ExCompanion") {
                    AddQuestSteps(content, companion, player.Quests, provider);
                    if (companion.Name == "Laarthyr" && membership == null && Etude(WantsCorsair) == "Started") {
                        statusText = "Recruitment interest";
                        content.Add(Recommendation("Laarthyr · Recruitment", "After the reconstruction, ask Inquisitor Millicentilia to let you take over her arrangement with Laarthyr. Interest alone does not add him to the roster."));
                    }
                    if (companion.Name == "Raakhti" && RitualResolved(Reached) && !recruited) {
                        content.Add(Recommendation("Review the ritual outcome", "Check the recorded return and departure milestones below. The Decisions page explains which reply starts the return and travel records."));
                    }
                }
                if (recruited) {
                    var leads = studies.Where(s => s.Unit == companion.Unit).Distinct().Select(s =>
                        new GameDataCheck(provider.GetNameOrBlueprint(s.Clue), "Review", GameDataCheckState.Pending, provider.GetNameOrBlueprint(s.Case))).ToArray();
                    if (leads.Length > 0) {
                        string hint = membership == "Remote" ? "A reserve companion can participate only in capital party mode."
                            : membership == "InPartyDetached" ? "Bring this companion back into the active squad for analysis."
                            : "This companion is in the active squad.";
                        content.Add(Recommendation("Inquisition · Pending assessments", hint + " Check the remaining requirements under Studies."));
                        content.Add(Checklist("Clues to study", leads));
                    }
                }
                if (current.Count > 0) {
                    content.Add(Recommendation("Dialogue to review", "This conversation appears in the save. If you can still choose a reply, these choices affect the listed outcomes."));
                    content.Add(Checklist("Choices and effects", current));
                }
                if (history.Count > 0) {
                    content.Add(Checklist("Selected replies and expected effects", history));
                }
                if (choices.Count > 0) {
                    AddGuideSpoilers(content, "Other choices and effects", [
                        Message("These replies lead to the listed story records. An unrecorded reply may already be unavailable."),
                        Checklist("Dialogue answers", choices)
                    ]);
                }
                if (recorded.Count > 0) {
                    content.Add(Checklist("Recorded milestones", recorded));
                }
                else {
                    content.Add(Message("No matching milestones recorded."));
                }
                if (pending.Count > 0) {
                    content.Add(new GameDataDisclosure("Reveal other story milestones",
                        Checklist("Possible events · Some outcomes are mutually exclusive", pending)));
                }
                var dialogs = companion.Milestones.Where(m => m.Group == "Dialogs"
                    && groups.GetValueOrDefault("Dialogs")?.ContainsKey(m.Id) == true).ToArray();
                var replies = new List<string[]>();
                if (provider is W40KDHBlueprintProvider blueprints) {
                    foreach (var dialog in dialogs) {
                        foreach (string answer in blueprints.Conversations.Selected(dialog.Id, groups)) {
                            if (blueprints.Cases?.Source(answer) is string text) {
                                replies.Add([dialog.Label, text]);
                            }
                        }
                    }
                }
                if (replies.Count > 0) {
                    content.Add(new GameDataDisclosure($"Recorded replies ({replies.Count})", Object([
                        Message("Selected replies linked to these conversations. The save does not record their order."),
                        new GameDataTable(["Conversation", "Reply"], replies)
                    ])));
                }
                if (recruited || recorded.Count > 0 || history.Count > 0 || current.Count > 0) {
                    string romance = Etude(companion.RomanceGroup);
                    var direction = recorded.Where(c => c.Detail is "Etudes" or "Flags" or "Quests")
                        .Select(c => $"{c.Label} · {c.Status}");
                    overview.Add(new(companion.Name, statusText,
                        recorded.Any(c => c.State == GameDataCheckState.Failed) ? GameDataCheckState.Warning : GameDataCheckState.Neutral,
                        direction.Any() ? string.Join(" / ", direction) : "No outcome recorded"));
                    if (romance != null) {
                        content.Add(new GameDataDisclosure("Romance record", Message(
                            $"The parent group is recorded as {romance}. This group can start before recruitment. No verified romance status is available.")));
                    }
                    string rosterLabel = unit?.CharacterLevel is int level ? $"{statusText} · Level {level}" : statusText;
                    active.Add(Object(companion.Name, [Message(rosterLabel), .. content]));
                }
                else {
                    others.Add(new GameDataBrowserEntry(companion.Name, "Other companions", statusText, "", _ => Object(content)));
                }
            }

            var sections = new List<IGameData>();
            if (active.Count > 0) {
                sections.Add(Checklist("Current story records", overview));
            }
            else {
                sections.Add(Message("No regular companions or tracked encounters recorded yet."));
            }
            if (others.Count > 0) {
                sections.Add(new GameDataDisclosure("Reveal remaining companions", new GameDataBrowser(() => others, [])));
            }
            sections.Add(Message("The playtest starts romance groups before recruitment. These records cannot confirm a relationship."));
            return [Object("Overview", sections), .. active];
        }

        // OWL v3 playtest. Use specific quest, conversation and outcome IDs. Parent etudes
        // such as CompanionSpy and Spy_Romance are initialised even in early saves.
        private static void AddQuestSteps(List<IGameData> content, Companion companion, IReadOnlyList<W40KDHQuest> quests,
            BlueprintProvider provider)
        {
            foreach (var quest in quests ?? []) {
                var tracked = companion.Milestones.FirstOrDefault(m => m.Group == "Quests" && m.Id == quest.Blueprint);
                if (tracked != null && quest.State == "Failed") {
                    content.Add(Recommendation(tracked.Label, "This quest failed. Review its objectives and recorded dialogue.", GameDataMessageType.Warning));
                }
                if (quest.State != "Started") {
                    continue;
                }
                if (tracked != null) {
                    content.Add(W40KDHGuideProgress.QuestStep(quest, provider)
                        ?? Recommendation(tracked.Label, "This quest is active. Check its next objective in the journal."));
                    continue;
                }
                foreach (var milestone in companion.Milestones.Where(m => m.Group == "Objectives")) {
                    if (quest.Objectives.Any(o => o.Blueprint == milestone.Id && o.Visible && o.State == "Started")) {
                        content.Add(Recommendation("Active objective", milestone.Label));
                    }
                }
            }
        }

        private static bool RitualResolved(System.Func<string, bool> reached) =>
            reached(W40KDHDecisions.ReturnEtude) || reached("8c431e42828c49f5bc2db144a2d5e132")
            || reached("ec2b840e70d44ffda02f6875a1998de5") || reached("d1ade2d54cf84cb2aa14e22dafe794c4");

        internal static string NameFor(string unit) => Companions.FirstOrDefault(c => c.Unit == unit)?.Name;

        private static readonly Companion[] Companions = [
            new("Haymar Devos", "5820bb4a67764af2b99ed6a01e6cb86b", "eb2f169d6be44f3183888fbc903d47d5", [
                new("Objectives", "a480816cfc0b409a8591d208cd4743bd", "Find the fighter"),
                new("Dialogs", "749b0d377edf489d9f554fc585a7f5cb", "First meeting with Epione and Haymar"),
                new("Flags", "e231faa235034d33a9000ac0ebb2b77b", "Joint scene with Epione"),
                new("Dialogs", "780a3299f200411ab77863c9dfa8c940", "Personal conversation"),
                new("Dialogs", "025a0adb97364e54b1527d9bf00a18bd", "Taking charge"),
                new("Etudes", "6424f01486324c92b59de77ae08ff665", "Chosen for the Chorda confrontation",
                    new Answer(Chorda, "98af81f3cdac406aaaef041b9f1a609d", "Haymar, take up your position."))
            ]),
            new("Epione Spes", "35bf6276c8b44dadac02be0a2bdb8f28", "e09fa5e93eaa4124a914e20864d7da5f", [
                new("Objectives", "47d0f7e77605494ab2abb99897e9bc42", "Find the chirurgeon"),
                new("Dialogs", "749b0d377edf489d9f554fc585a7f5cb", "First meeting with Epione and Haymar"),
                new("Flags", "e231faa235034d33a9000ac0ebb2b77b", "Joint scene with Haymar"),
                new("Dialogs", "19277e38d52641bcb28023db5596e456", "Personal conversation"),
                new("Quests", "13877a612e68467abb1b1b0e6082a0cd", "Spire business"),
                new("Dialogs", "919cc3022f7d43fda145c76aa08296c6", "After Marisportum"),
                new("Dialogs", "f0dd8b16e15a4b6aa83359841acfd9b3", "The quack doctor"),
                new("Etudes", "7fade1af80bf4ef788366feb4c7ba6d0", "Doctor recruited"),
                new("Flags", "57547fe0ee454b3e86eed7fe1db45b6f", "Radical counter"),
                new("Flags", "4906a48a659a4c6ca90395415a1c7e22", "Torian counter"),
                new("Etudes", "e9d13f3e5f2d4739b718c6462e069175", "Chosen for the Chorda confrontation",
                    new Answer(Chorda, "e94d130198274490bf6bdb5a97f69388", "Epione, I'm sending you."))
            ]),
            new("Saro", "95109c09e28a430f9fb37b3de8a9aac4", "60e4a27353674a279b6cfe9e3b5ac5ad", [
                new("Objectives", "e47bc08bea02489c902e5e29b3fe3add", "Find the psyker"),
                new("Dialogs", "3a11aa3b7d9f433abf8de496e8dd7b82", "First meeting"),
                new("Dialogs", "d9061ebc98804753a732543bb5d8a761", "Personal conversation"),
                new("Etudes", "781efcdbf03c47c69747469af8aa284d", "Chosen for the Chorda confrontation",
                    new Answer(Chorda, "75a50066a3814993886603c21b59500d", "Saro, if you would."))
            ]),
            new("Touma Ortos", "8301471195fc406ca7bb28a77baf5153", "fb4ed12bc1e740a28276f39a1c35528c", [
                new("Dialogs", "5fce02ce0e764f44bb0258b2f09167f7", "Reunion"),
                new("Flags", "14645b581d194772a2ecab5dc3e62988", "Conversation with Hesk"),
                new("Flags", "802bf5687fdd41ff9cebfbc126a59c15", "Recruitment flag"),
                new("Dialogs", "6434437152b74b65aadb7f7b1ae7e92c", "Personal conversation"),
                new("Dialogs", "e97dff27acde4dfb8e2266cafe3ded61", "Checking in"),
                new("Etudes", "be54e95d767a46989b66449acd3d1333", "Cover exposed"),
                new("Etudes", "c05c14a0cefa4523a4e8e20e8450b733", "Chosen for the Chorda confrontation")
            ]),
            new("Hypatia", "2b55d167a6af47e4a1907e867cb98df1", "1480e346f87140ae9a9d5e69f641b546", [
                new("Dialogs", "62e171ae58164fb3932a162898cc675a", "First meeting"),
                new("Quests", "884ae5d43eef458895f73b633cb2a17d", "Introduction"),
                new("Dialogs", "de54a3feefc94359bcf337c4250692e5", "Personal conversation"),
                new("Quests", "d61aee2cccfc4e55a39bac430a5dd9e1", "Limits of flesh"),
                new("Dialogs", "3bba3b09212340fba9e78ad710036a22", "Fusilier major"),
                new("Dialogs", "83dbac0a30614c2ab86d2e43142b4c11", "Heraldist"),
                new("Flags", "5308d19653b04cc7a554b02462dfc237", "Empress counter"),
                new("Flags", "221a2359037c44f6b71e49c97b1b4696", "Hermit counter"),
                new("Flags", "9ff47f56f0e6412f8b86dffb10f30d95", "Priestess counter"),
                new("Etudes", "e2c5cb4c8440469681145fdb6356146c", "Chosen for the Chorda confrontation",
                    new Answer(Chorda, "04c05f2d943640d2bf8749fadfc0940e", "Hypatia, you should go."))
            ]),
            new("Cogg", "5e6ca8974dfd48718afdcec6c49f0ced", "6769dba86d424745acf232139115d176", [
                new("Dialogs", "c4f29fe1b728439281c4eef36a05ddb9", "First meeting"),
                new("Dialogs", "01eac28fadc44e94895fe5d6112095cf", "Personal conversation"),
                new("Quests", "30f554c964c748208107f1ac16c34211", "The Missing Sergeant"),
                new("Cues", "25911f1e8cdc42179237f3c7f5bace0c", "Cogg accepts your command",
                    new Answer(CoggCommand, "4cc5fbccfc2a4b3fa227a19c5a2132ae", "Tell Cogg he is staying with you for now."),
                    new Answer(CoggCommand, "3ac226005c4142f5a8d58e47f036fc16", "Invoke the Inquisition and order Cogg into your service.")),
                new("Etudes", "b3c14c71ad8542dda364f1407f69ab84", "Journey to the Kroot"),
                new("Etudes", "4f0ff2bb585f4ad8a05b9204cb83987a", "Left alone",
                    new Answer(CoggFirstMeeting, "6058062faccf4dab9c643c113d98c41d", "To the void with this... I'm not getting involved. Farewell."),
                    new Answer(CoggCommand, "b992dcfbb8004f5d949e761f8b2834ed", "I helped you. But now you're on your own.")),
                new("Etudes", "4b52f3b430484ab6bb39a17f98df4cbd", "Reaction to Cogg")
            ]),
            new("Raakhti", "f5689d54dcdf4ab08ece1ea644856962", "16f579c5f6a7420e9ac64e296058519e", [
                new("Flags", "82e2e987b0d94a4880d5dd7e1ecc5ce3", "Introduction"),
                new("Dialogs", "b01ec922227b4989af3492e25840b297", "Personal conversation"),
                new("Etudes", "18bcd43375e440ce9847914f00854de0", "Travelling with the party"),
                new("Etudes", "8c431e42828c49f5bc2db144a2d5e132", "Sent away at the ritual",
                    new Answer(Ritual, "c8536dc297a1453d85d98fa266e2c028", "I do not care who you are or what happens to you. Get out of my sight!")),
                new("Etudes", W40KDHDecisions.ReturnEtude, "Return with the player",
                    new Answer(Ritual, W40KDHDecisions.ReturnAnswer, W40KDHDecisions.ReturnChoice)),
                new("Etudes", "ec2b840e70d44ffda02f6875a1998de5", "Recruitment closed"),
                new("Etudes", "d1ade2d54cf84cb2aa14e22dafe794c4", "Permanent departure"),
                new("Etudes", "e21e5ba220fd41858326952af3344af6", "Chosen for the Chorda confrontation",
                    new Answer(Chorda, "de92d2859bf045beaaabb92f7bcf4eba", "Ra'akhti?"))
            ]),
            new("Laarthyr", "e1dbaf72f5654c82aa81a9a49eb5d02f", "6171fde4e1eb40afb0de90149a1bcf8e", [
                new("Dialogs", "20f80d33866547e8996163effd520f77", "First meeting"),
                new("Etudes", "728bd8560acb4877bf601239b0820930", "Met Laarthyr"),
                new("Etudes", WantsCorsair, "Interest in recruiting Laarthyr",
                    new Answer(LaarthyrMeeting, "139ac122df6e4af8995b9ee43fe2007c", "Agreed. I will make arrangements with the Inquisitor."),
                    new Answer(LaarthyrMeeting, "757b58e76f8140a0bd161af6fc26fe60", "I'll think about it.")),
                new("Cues", "1d2d1468e0ff4d9ab4b2586688ade548", "Millicentilia approved the arrangement",
                    new Answer(Arrangement, "a5de3710dc1441aa9c9cbf8964b48b31", "After the reconstruction, ask to take over the arrangement with Laarthyr.")),
                new("Quests", "907ca70dbca54426a20ee6d18e3962eb", "Songs of the Depths"),
                new("Objectives", "95948cb66755490cb46198a4d26290f2", "Speak to Laarthyr"),
                new("Dialogs", "d05d1e9214324218b2c35614921a924b", "Personal conversation"),
                new("Dialogs", "a58f6f96d7fa4daeb18fd16dadeed76c", "Private conversation"),
                new("Etudes", "b943ab9aff924a7b8d96fe854638f1da", "Chosen for the Chorda confrontation",
                    new Answer(Chorda, "6edb63cfab4f4963bfcec26cd4eee260", "Laarthyr. If it's not too much trouble."))
            ]),
            new("Aspyce Chorda", "37d20ce621234877b0b1b742b27d467a", "262a53b5dd364d01b4e8c970f5bb8724", [
                new("Dialogs", "9e5207f1defb47818ecd0fc76411f088", "Personal conversation"),
                new("Etudes", "1ea9250c422c422da9d1da95c2ec3e8a", "Friendship outcome")
            ]),
            new("Discordance", "512c7dd08ceb4d85ab73cf1d2b7dbb01", "81d3756e6add4a70814c6c1d62bb9d85", [
                new("Dialogs", "5c1cd66e7140450691207c8c06f76247", "First meeting"),
                new("Dialogs", "6cbfc27ee229416fba733651c704301a", "Personal conversation"),
                new("Etudes", "77930a177a9346d6a3c38efe9372190b", "Chosen for the Chorda confrontation",
                    new Answer(Chorda, "ce08df8077e14237920677a232d772b7", "Discordance, you will go."))
            ])
        ];
    }
}
