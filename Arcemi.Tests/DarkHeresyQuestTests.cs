using Arcemi.Models.Warhammer40KDarkHeresy;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyQuestTests
    {
        private static byte[] SavedObjective() =>
            [0, 0, 3, 11, 0, 0, 8, 13, 0, 0, 4, .. "None"u8, 3, 11, 0, 0];

        private static W40KDHQuestObjective Bind(byte[] bytes)
        {
            var objective = new W40KDHQuestObjective("step", "None");
            objective.Bind(bytes, [new(0, 1, bytes.Length - 1)], new(6, 7, 8), new(2, 3, 3), new(15, 16, 3));
            return objective;
        }

        [Theory]
        [InlineData("Started", 1, 1)]
        [InlineData("Completed", 0, 1)]
        [InlineData("Failed", 0, 1)]
        [InlineData("None", 0, 0)]
        public void StateAndActivityFollowObjectiveTransitions(string state, int active, int attention)
        {
            byte[] bytes = SavedObjective();
            var step = Bind(bytes);
            Assert.True(step.IsReadOnly);
            step.EnableEditing();
            step.State = state;
            var edits = new List<(int Start, int End, byte[] Value)>();
            Assert.Equal(state.Length - 4, W40KDHQuestState.Stage(bytes, [step], edits));
            Assert.Equal(active, bytes[5]);
            Assert.Equal(attention, bytes[18]);
            step.AcceptChanges();
            Assert.False(step.HasChanges);
            step.State = "Invalid";
            Assert.Equal(state, step.State);
        }

        [Fact]
        public void UnknownEnumEncodingAndMalformedFlagsRemainReadOnly()
        {
            foreach (int offset in new[] { 2, 3, 5, 6, 7, 9, 10, 11, 16, 18 }) {
                byte[] bytes = SavedObjective();
                bytes[offset] = 255;
                var step = Bind(bytes);
                step.EnableEditing();
                Assert.True(step.IsReadOnly);
                step.State = "Started";
                Assert.False(step.HasChanges);
            }
        }

        [Fact]
        public void RejectsChangedSourceBytesAndPreservesUnknownStates()
        {
            byte[] bytes = SavedObjective();
            var step = Bind(bytes);
            step.EnableEditing();
            step.State = "Started";
            bytes[11] = 0;
            Assert.Throws<InvalidDataException>(() => W40KDHQuestState.Stage(bytes, [step], new()));
            var unknown = new W40KDHQuestObjective("other", "Postponed");
            unknown.EnableEditing();
            unknown.State = "Started";
            Assert.Equal("Postponed", unknown.State);
        }
    }
}
