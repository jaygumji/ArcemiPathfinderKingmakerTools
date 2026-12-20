using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.Kingmaker
{
    internal class KingmakerGameStateModel : IGameStateModel
    {
        private readonly IGameResourcesProvider Res = GameDefinition.Pathfinder_Kingmaker.Resources;
        public KingmakerGameStateModel(PlayerModel player, Func<string, bool> inParty, Func<string> protagonistGender)
        {
            Ref = player;
            QuestBook = new KingmakerGameStateQuestBookModel(player.QuestBook);
            if (player.EtudesSystem is { } etudes) Etudes = new JsonGameStateEtudes(etudes);
            A = Ref.GetAccessor();
            var dialog = A.Object<RefModel>("m_Dialog")?.GetAccessor();
            if (dialog != null) {
                var history = new KingmakerDialogue(dialog, Res.Blueprints);
                var sections = new List<IGameDataObject>();
                if (player.UnlockableFlags?.Items is { } flags && history.HasStoryHistory) {
                    var guide = new KingmakerStoryGuide(flags, history, Res.Blueprints, inParty, QuestBook, protagonistGender);
                    sections.Add(guide.Romances());
                    sections.Add(guide.Companions());
                    sections.Add(guide.Create());
                }
                sections.Add(history.Create());
                Sections = sections;
            }
        }

        public PlayerModel Ref { get; }
        public bool IsSupported => true;
        public IGameStateQuestBook QuestBook { get; }
        public IGameStateEtudes Etudes { get; }
        public ModelDataAccessor A { get; }
        public IReadOnlyList<IGameDataObject> Sections { get; } = Array.Empty<IGameDataObject>();
    }

    internal class KingmakerGameStateQuestBookModel : IGameStateQuestBook
    {
        public KingmakerGameStateQuestBookModel(QuestBookModel @ref)
        {
            Ref = @ref;
            Entries = @ref.GetAccessor().List<RefModel>("PersistentQuests").Select(q => new KingmakerGameStateQuestEntry(q)).ToArray();
        }

        public QuestBookModel Ref { get; }
        public IReadOnlyList<IGameStateQuestEntry> Entries { get; }
    }

    internal class KingmakerGameStateQuestEntry : IGameStateQuestEntry
    {
        private readonly IGameResourcesProvider Res = GameDefinition.Pathfinder_Kingmaker.Resources;
        public KingmakerGameStateQuestEntry(RefModel @ref)
        {
            Ref = @ref;
            A = @ref.GetAccessor();
            StateOptions = new[] {
                new DataOption("None"),
                new DataOption("Started"),
                new DataOption("Completed"),
                new DataOption("Failed"),
            };
            Objectives = A.List<RefModel>("PersistentObjectives").Select(o => new KingmakerGameStateQuestObjectiveEntry(o, StateOptions)).ToArray();
        }

        public RefModel Ref { get; }
        public ModelDataAccessor A { get; }

        public string Name => Res.Blueprints.GetNameOrBlueprint(Blueprint);
        public string Blueprint => A.Value<string>();
        public string State { get => A.Value<string>("m_State"); set => A.Value(value, "m_State"); }
        public bool IsCompleted => State.Eq("Completed");
        public IReadOnlyList<DataOption> StateOptions { get; }
        public IReadOnlyList<IGameStateQuestObjectiveEntry> Objectives { get; }
    }

    internal class KingmakerGameStateQuestObjectiveEntry : IGameStateQuestObjectiveEntry
    {
        private readonly IGameResourcesProvider Res = GameDefinition.Pathfinder_Kingmaker.Resources;
        public KingmakerGameStateQuestObjectiveEntry(RefModel @ref, IReadOnlyList<DataOption> stateOptions)
        {
            Ref = @ref;
            A = @ref.GetAccessor();
            StateOptions = stateOptions;
        }

        public RefModel Ref { get; }
        public ModelDataAccessor A { get; }

        public string Name => Res.Blueprints.GetNameOrBlueprint(Blueprint);
        public string Blueprint => A.Value<string>();
        public string State { get => A.Value<string>("m_State"); set => A.Value(value, "m_State"); }
        public IReadOnlyList<DataOption> StateOptions { get; }
    }

}