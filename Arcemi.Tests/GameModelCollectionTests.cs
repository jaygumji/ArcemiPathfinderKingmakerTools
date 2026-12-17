using Arcemi.Models;
using System;
using System.Collections.Generic;
using Xunit;

namespace Arcemi.Tests
{
    public class GameModelCollectionTests
    {
        [Fact]
        public void RemoveAndClearRespectPerEntryRestrictions()
        {
            var writer = new SelectiveWriter();
            IGameModelCollection<int> collection = new GameModelCollection<int>(new[] { 1, 2, 3, 4 }, writer);
            Assert.True(collection.IsRemoveEnabled);
            Assert.False(collection.CanRemove(1));
            Assert.False(collection.Remove(1));
            Assert.False(((IGameModelCollection)collection).Remove(3));
            Assert.True(collection.CanRemove(2));
            Assert.True(collection.Remove(2));
            collection.Clear();
            Assert.Equal(new[] { 1, 3 }, collection);
            Assert.Equal(new[] { 2, 4 }, writer.Removed);
        }

        private sealed class SelectiveWriter : GameModelCollectionWriter<int>
        {
            public List<int> Removed { get; } = new();
            public override bool IsAddEnabled => false;
            public override int Add(AddCollectionItemArgs args) => throw new NotSupportedException();
            public override int Insert(int index, AddCollectionItemArgs args) => throw new NotSupportedException();
            public override bool CanRemove(int model) => model % 2 == 0;
            public override void Remove(RemoveCollectionItemArgs<int> args) => Removed.Add(args.GameModel);
        }
    }
}
