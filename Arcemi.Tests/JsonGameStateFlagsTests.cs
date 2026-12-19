using Arcemi.Models;
using Arcemi.Models.PathfinderWotr;
using Newtonsoft.Json.Linq;
using System.Linq;
using Xunit;

namespace Arcemi.Tests
{
    public class JsonGameStateFlagsTests
    {
        private const string Saved = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string Available = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        private const string Unknown = "cccccccccccccccccccccccccccccccc";

        private static FlagsContainerModel Flags(params string[] ids)
        {
            var data = new JObject {
                ["$id"] = "1",
                ["m_UnlockedFlags"] = new JArray(ids.Select((id, i) => new JObject { ["Key"] = id, ["Value"] = -i }))
            };
            var refs = new References();
            refs.VisitTree(null, data);
            return new FlagsContainerModel(new ModelDataAccessor(data, refs));
        }

        private static BlueprintProvider Provider()
        {
            var provider = new WotrBlueprintProvider();
            provider.SetEntries([
                new() { Guid = Saved, Name = "Existing", TypeFullName = WotrBlueprintProvider.UnlockableFlag.FullName },
                new() { Guid = Available, Name = "NewCounter", TypeFullName = WotrBlueprintProvider.UnlockableFlag.FullName },
                new() { Guid = "old", Name = "Old", TypeFullName = WotrBlueprintProvider.UnlockableFlag.FullName, IsLegacy = true },
                new() { Guid = "other", Name = "Other", TypeFullName = WotrBlueprintProvider.Etude.FullName }
            ]);
            return provider;
        }

        [Fact]
        public void AddEditAndRestoreKeepZeroDistinctFromAbsence()
        {
            var flags = Flags(Saved, Unknown);
            var table = flags.FlagTable(Provider());
            var editor = table.FlagEditor;
            var row = Assert.Single(editor.Locked.Rows);
            Assert.Equal(Available, table.FlagId(row));
            editor.SetUnlocked(Available, true);
            editor.SetUnlocked(Available, true);
            Assert.Equal(0, flags.Items.Single(f => f.Key == Available).Value);
            Assert.Contains(row, table.Rows);
            var cell = table.IntegerCell(row, 1);
            cell.Value = -927;
            Assert.Same(row, Assert.Single(table.Search(" -927 ")));
            Assert.True(editor.IsModified(Available));
            editor.Restore(Available);
            cell.Value = 42;
            Assert.Same(row, Assert.Single(editor.Locked.Rows));
            Assert.False(editor.IsModified(Available));
            Assert.Equal(new[] { Saved, Unknown }, flags.Items.Select(f => f.Key));
        }

        [Fact]
        public void ReopeningReflectsGuideEditsAndRestoresMissingBlueprintsInOrder()
        {
            var flags = Flags(Saved, Unknown, Available);
            var provider = new WotrBlueprintProvider();
            var table = flags.FlagTable(provider);
            table.FlagEditor.SetUnlocked(Unknown, false);
            flags.Items[0].Value = 15;
            var reopened = flags.FlagTable(provider);
            Assert.Equal("15", Assert.Single(reopened.Search(Saved))[1]);
            Assert.Equal(Unknown, Assert.Single(reopened.FlagEditor.Locked.Rows)[2]);
            reopened.FlagEditor.Restore(Unknown);
            reopened.FlagEditor.Restore(Saved);
            Assert.Equal(new[] { Saved, Unknown, Available }, flags.Items.Select(f => f.Key));
            Assert.Equal(new[] { 0, -1, -2 }, flags.Items.Select(f => f.Value));
        }

        [Fact]
        public void AmbiguousRowsAreVisibleAndCannotBeChanged()
        {
            var flags = Flags(Saved, Saved.ToUpperInvariant());
            var table = flags.FlagTable(Provider());
            Assert.False(table.FlagEditor.CanChange(Saved));
            table.FlagEditor.SetUnlocked(Saved, false);
            Assert.Equal(2, flags.Items.Count);
            Assert.All(table.Rows, row => Assert.Null(table.IntegerCell(row, 1)));
        }
    }
}
