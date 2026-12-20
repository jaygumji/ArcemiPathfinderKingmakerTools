using System;
using System.Collections.Generic;

namespace Arcemi.Models
{
    public interface IGameDataTabs : IGameData
    {
        IReadOnlyList<IGameDataObject> Pages { get; }
    }

    public interface IGameDataChecklist : IGameData
    {
        string Title { get; }
        IReadOnlyList<GameDataCheck> Items { get; }
    }

    public enum GameDataCheckState
    {
        Neutral,
        Pending,
        Complete,
        Warning,
        Missed,
        Failed
    }

    public sealed record GameDataCheck(string Label, string Status, GameDataCheckState State, string Detail = null);

    public interface IGameDataRecommendation : IGameData
    {
        string Title { get; }
        string Detail { get; }
        GameDataMessageType Type { get; }
        IGameDataAction Action { get; }
    }

    public static partial class GameDataModels
    {
        private sealed class GuideTabs(Func<IReadOnlyList<IGameDataObject>> build) : IGameDataTabs
        {
            public IReadOnlyList<IGameDataObject> Pages => build();
        }

        private sealed record GuideChecklist(string Title, IReadOnlyList<GameDataCheck> Items) : IGameDataChecklist;
        private sealed record GuideRecommendation(string Title, string Detail, GameDataMessageType Type,
            IGameDataAction Action) : IGameDataRecommendation;

        internal static void AddGuideSpoilers(List<IGameData> content, string title, IReadOnlyList<IGameData> choices)
        {
            if (choices.Count > 0) {
                content.Add(Object($"{title} · Spoilers", choices, isCollapsable: true));
            }
        }

        public static IGameDataTabs Tabs(Func<IReadOnlyList<IGameDataObject>> build) => new GuideTabs(build);

        public static IGameDataChecklist Checklist(string title, IReadOnlyList<GameDataCheck> items) =>
            new GuideChecklist(title, items);

        public static IGameDataRecommendation Recommendation(string title, string detail,
            GameDataMessageType type = GameDataMessageType.Info, IGameDataAction action = null) =>
            new GuideRecommendation(title, detail, type, action);
    }
}
