using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed record W40KDHMarkReward(string Axis, int Mark, int Points, string Feature)
    {
        public static string Describe(string text)
        {
            string plain = Regex.Replace(text, @"\{(?:g\|[^{}]+|/g)\}|</?u>", string.Empty);
            return Regex.Replace(plain, @"\{uip\|[^{}]+\}", "[variable]");
        }
    }

    internal sealed record W40KDHShift(string Axis, int Rank, string Source, bool NewMark);

    internal sealed record W40KDHAlignment(IReadOnlyDictionary<string, int> Ranks,
        IReadOnlyDictionary<string, int> Marks, IReadOnlyList<W40KDHShift> History,
        IReadOnlyDictionary<string, int> Offsets = null)
    {
        internal const string RootType = "Kingmaker.Blueprints.Root.BlueprintAlignmentMarksRoot";
        private readonly Dictionary<string, int> _changes = new();
        private readonly Dictionary<string, int> _saved = new();
        private readonly Dictionary<string, (int Min, int Max)> _ranges = new();
        public bool CanEdit => _ranges.Count > 0;
        public bool HasChanges => _changes.Count != _saved.Count || _changes.Any(p => !_saved.TryGetValue(p.Key, out int value) || value != p.Value);

        public void AcceptChanges()
        {
            _saved.Clear();
            foreach (var (axis, points) in _changes) {
                _saved.Add(axis, points);
            }
        }

        public static int[] ReadThresholds(ReadOnlySpan<byte> data) => ReadThresholds(data, out _);

        public static int[] ReadThresholds(ReadOnlySpan<byte> data, out IReadOnlyList<W40KDHMarkReward> rewards)
        {
            rewards = [];
            var found = new List<W40KDHMarkReward>();
            // The playtest stores five mark definitions per axis, each with a list of granted facts.
            if (data.Length < 30 || BinaryPrimitives.ReadInt32LittleEndian(data[26..]) != 20) {
                return null;
            }
            data = data[30..];
            int[] thresholds = new int[6];
            for (int axis = 1; axis <= 8; axis *= 2) {
                for (int mark = 1; mark <= 5; mark++) {
                    if (data.Length < 12 || BinaryPrimitives.ReadInt32LittleEndian(data) != axis) {
                        return null;
                    }
                    int value = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
                    int count = BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
                    if (value <= thresholds[mark - 1] || (axis != 1 && thresholds[mark] != value)
                        || count < 0 || count > (data.Length - 12) / 33) {
                        return null;
                    }
                    thresholds[mark] = value;
                    data = data[12..];
                    for (int i = 0; i < count; i++) {
                        if (data[0] != 32 || !Guid.TryParseExact(Encoding.ASCII.GetString(data.Slice(1, 32)), "N", out var feature)) {
                            return null;
                        }
                        string direction = axis switch {
                            1 => "Xenophilia", 2 => "Xanthite", 4 => "Monodominance", 8 => "Torian",
                            _ => throw new InvalidDataException("Unknown alignment axis.")
                        };
                        found.Add(new W40KDHMarkReward(direction, mark, value, feature.ToString("N")));
                        data = data[33..];
                    }
                }
            }
            rewards = found;
            return thresholds;
        }

        public void EnableEditing(int[] thresholds)
        {
            if (thresholds is not [0, _, _, _, _, _] || thresholds.Zip(thresholds.Skip(1)).Any(p => p.First >= p.Second)
                || Ranks == null || Marks == null || Offsets == null || Offsets.Count != Ranks.Count
                || Offsets.Values.Distinct().Count() != Offsets.Count) {
                return;
            }
            foreach (var (axis, points) in Ranks) {
                if (!Offsets.ContainsKey(axis) || Opposite(axis) == null || !Marks.TryGetValue(axis, out int mark)
                    || mark < 0 || mark >= thresholds.Length) {
                    continue;
                }
                // A blocked shift can increase points without advancing the stored mark.
                // Keep that axis read-only without disabling the other point fields.
                int min = thresholds[mark];
                int max = mark == thresholds.Length - 1 ? int.MaxValue : thresholds[mark + 1] - 1;
                if (points >= min && points <= max) {
                    _ranges[axis] = (min, max);
                }
            }
        }

        private static string Opposite(string axis) => axis switch {
            "Monodominance" => "Torian",
            "Torian" => "Monodominance",
            "Xanthite" => "Xenophilia",
            "Xenophilia" => "Xanthite",
            _ => null
        };

        // PartUnitAlignment.CanHaveMarkInAxis checks opposition at mark 2 and a single main axis at mark 4.
        internal string Blocker(string axis, int target)
        {
            if (Marks == null || Opposite(axis) is not string opposite || !Marks.TryGetValue(opposite, out int other)) {
                return "Opposing mark unknown";
            }
            if (target >= 2 && other >= 2) {
                return $"{opposite} has reached mark {other}";
            }
            if (target >= 4) {
                foreach (var pair in Marks) {
                    if (pair.Key != axis && pair.Value >= 4) {
                        return $"{pair.Key} is already the main alignment";
                    }
                }
            }
            return null;
        }

        private int Value(string axis) => _changes.GetValueOrDefault(axis, Ranks[axis]);

        private void Set(string axis, int points)
        {
            var range = _ranges[axis];
            points = Math.Clamp(points, range.Min, range.Max);
            if (points == Ranks[axis]) {
                _changes.Remove(axis);
            }
            else {
                _changes[axis] = points;
            }
        }

        public void WriteTo(byte[] bytes)
        {
            foreach (var (axis, value) in _changes) {
                var field = bytes.AsSpan(Offsets[axis], 4);
                if (BinaryPrimitives.ReadInt32LittleEndian(field) != Ranks[axis]) {
                    throw new InvalidDataException("Alignment points differ from the loaded save.");
                }
                BinaryPrimitives.WriteInt32LittleEndian(field, value);
            }
        }

        public void Verify(W40KDHAlignment reopened)
        {
            if (reopened?.Ranks == null || reopened.Marks == null || Ranks.Any(p => reopened.Ranks.GetValueOrDefault(p.Key, -1) != Value(p.Key))
                || !Marks.OrderBy(p => p.Key).SequenceEqual(reopened.Marks.OrderBy(p => p.Key)) || !History.SequenceEqual(reopened.History)) {
                throw new InvalidDataException("Could not verify alignment changes.");
            }
        }

        public IGameDataObject Create(BlueprintProvider provider)
        {
            var content = new List<IGameData>();
            if (CanEdit) {
                content.Add(Message("Point edits preserve marks, abilities and recorded choices. Set points just below a threshold to let the game process the next eligible increase."));
                var rows = new List<IGameDataObject>();
                foreach (string axis in Ranks.Keys.OrderByDescending(Value)) {
                    if (!_ranges.TryGetValue(axis, out var range)) {
                        string saved = Marks.TryGetValue(axis, out int recorded) ? $"mark {recorded}" : "unknown mark";
                        content.Add(Message($"{axis} · {Value(axis)} points · {saved}. The saved points and mark could not be matched.", GameDataMessageType.Warning));
                        continue;
                    }
                    int mark = Marks[axis];
                    string bounds = mark == 5 ? $"{range.Min}+" : $"{range.Min}–{range.Max}";
                    IGameData next = mark == 5 ? Separator("Final mark reached", size: GameDataSize.Medium)
                        : Blocker(axis, mark + 1) is string reason ? Separator($"Mark {mark + 1} blocked · {reason}", size: GameDataSize.Medium)
                        : GameDataModels.Action($"Set to {range.Max}", () => Set(axis, range.Max),
                            () => Value(axis) != range.Max, size: GameDataSize.Medium);
                    rows.Add(Object($"{axis} · Mark {mark} ({bounds})", [
                        Integer("Points", this, a => a.Value(axis), (a, value) => a.Set(axis, value),
                            range.Min, range.Max, size: GameDataSize.Small, refreshOnChange: true),
                        next
                    ]));
                }
                content.Add(RowList(new GameModelCollection<IGameDataObject>(rows), nameSize: GameDataSize.Large));
            }
            else if (Ranks?.Count > 0) {
                content.Add(Checklist("Current alignment", Ranks.OrderByDescending(p => p.Value).Select(p =>
                    new GameDataCheck(p.Key, $"{p.Value} points", GameDataCheckState.Neutral,
                        Marks?.TryGetValue(p.Key, out int mark) == true ? $"Mark {mark}" : null)).ToArray()));
            }
            if (provider is W40KDHBlueprintProvider blueprints && blueprints.MarkRewards.Count > 0) {
                var rows = new List<string[]>();
                foreach (var reward in blueprints.MarkRewards.OrderBy(r => r.Mark).ThenBy(r => r.Axis)) {
                    string state = "Unknown";
                    if (Marks?.TryGetValue(reward.Axis, out int attained) == true) {
                        state = reward.Mark <= attained ? "Reached" : Blocker(reward.Axis, reward.Mark) is string reason
                            ? "Blocked · " + reason : reward.Mark == attained + 1 ? "Next" : "Later";
                    }
                    rows.Add([reward.Axis, reward.Mark.ToString(), reward.Points.ToString(), state,
                        provider.GetNameOrBlueprint(reward.Feature), blueprints.MarkDescription(reward.Feature) ?? "—"]);
                }
                content.Add(Separator("Alignment rewards", GameDataSeparatorType.Header));
                content.Add(Message("Search for Next to see the next reward on each axis. Reached reflects your saved marks. The game calculates variable effects during play."));
                content.Add(new GameDataTable(["Axis", "Mark", "Points", "Progress", "Reward", "Effect"], rows) { CompactColumns = [0, 1, 2] });
            }
            if (History.Count > 0) {
                content.Add(Separator("Recorded shifts · Most recent first", GameDataSeparatorType.Header));
                content.Add(new GameDataTable(["Axis", "Change", "Source", "New mark"], History.Reverse().Select(h =>
                    new[] { h.Axis, h.Rank.ToString("+0;-0;0"), provider.GetNameOrBlueprint(h.Source) ?? "Unknown",
                        h.NewMark ? "Yes" : "—" }).ToArray()) { CompactColumns = [0, 1, 3] });
            }
            if (content.Count == 0) {
                content.Add(Message("No readable alignment records in this save."));
            }
            return Object("Alignment", content);
        }
    }
}
