using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using System.Linq;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    public sealed class W40KRTGameStateModel : IGameStateModel
    {
        private const string EtudeFactType = "Kingmaker.AreaLogic.Etudes.Etude, Code";

        public W40KRTGameStateModel(PlayerModel player, IReadOnlyList<IGameUnitModel> characters)
        {
            Player = player;
            QuestBook = new W40KRTGameStateQuestBookModel(player.QuestBook);
            if (player.EtudesSystem is { } etudes) {
                Etudes = new JsonGameStateEtudes(etudes, EtudeFactType, PrepareEtudeFact);
                Sections = W40KRTStoryGuide.Create(player, Etudes, characters);
            }
        }

        public PlayerModel Player { get; }
        public bool IsSupported => true;
        public IGameStateQuestBook QuestBook { get; }
        public IGameStateEtudes Etudes { get; }
        public IReadOnlyList<IGameDataObject> Sections { get; } = Array.Empty<IGameDataObject>();

        private static void PrepareEtudeFact(IReferences refs, JObject obj)
        {
            obj.Add("$type", EtudeFactType);
            obj.Add("m_Components", new JArray());
            obj.Add(nameof(EtudeFactItemModel.UniqueId), Guid.NewGuid().ToString("N"));
            obj.Add(nameof(EtudeFactItemModel.IsActive), false);
            obj.Add(nameof(EtudeFactItemModel.IsCompleted), false);
            obj.Add(nameof(EtudeFactItemModel.CompletionInProgress), false);
        }
    }

    internal class W40KRTGameStateQuestBookModel : IGameStateQuestBook
    {
        public W40KRTGameStateQuestBookModel(QuestBookModel @ref)
        {
            Ref = @ref;
            Entries = @ref.Facts.Items.OfType<QuestFactItemModel>().Select(q => new W40KRTGameStateQuestEntry(q)).ToArray();
        }

        public QuestBookModel Ref { get; }
        public IReadOnlyList<IGameStateQuestEntry> Entries { get; }
    }

    internal class W40KRTGameStateQuestEntry : IGameStateQuestEntry
    {
        private readonly IGameResourcesProvider Res = GameDefinition.Warhammer40K_RogueTrader.Resources;
        public W40KRTGameStateQuestEntry(QuestFactItemModel @ref)
        {
            Ref = @ref;
            StateOptions = new[] {
                new DataOption("None"),
                new DataOption("Started"),
                new DataOption("Completed"),
                new DataOption("Failed"),
            };
            Objectives = @ref.PersistentObjectives.Select(o => new W40KRTGameStateQuestObjectiveEntry(o, StateOptions)).ToArray();
        }

        public QuestFactItemModel Ref { get; }

        public string Blueprint => Ref.Blueprint;
        public string Name => Res.Blueprints.GetNameOrBlueprint(Blueprint);
        public string State { get => Ref.State; set => Ref.State = value; }
        public bool IsCompleted => Ref.State.Eq("Completed");
        public IReadOnlyList<DataOption> StateOptions { get; }
        public IReadOnlyList<IGameStateQuestObjectiveEntry> Objectives { get; }
    }

    internal class W40KRTGameStateQuestObjectiveEntry : IGameStateQuestObjectiveEntry
    {
        private readonly IGameResourcesProvider Res = GameDefinition.Warhammer40K_RogueTrader.Resources;
        public W40KRTGameStateQuestObjectiveEntry(PersistentObjectiveModel @ref, IReadOnlyList<DataOption> stateOptions)
        {
            Ref = @ref;
            StateOptions = stateOptions;
        }

        public PersistentObjectiveModel Ref { get; }
        public string Blueprint => Ref.Blueprint;
        public string Name => Res.Blueprints.GetNameOrBlueprint(Blueprint);
        public string State { get => Ref.State; set => Ref.State = value; }
        public IReadOnlyList<DataOption> StateOptions { get; }
    }

}