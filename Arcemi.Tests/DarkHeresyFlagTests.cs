using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyFlagTests
    {
        private const string Flag = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string Etude = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        [Fact]
        public void CatalogSeparatesFlagsFromEtudesAndSkipsLegacyFlags()
        {
            var provider = new W40KDHBlueprintProvider();
            provider.SetEntries([
                new() { Guid = Flag, Name = "Counter", TypeFullName = W40KDHOwlTraversal.FlagBlueprint + ", Code, Version=0.0.0.0" },
                new() { Guid = Etude, Name = "Progress", TypeFullName = EtudeRelationships.EtudeType + ", Code" },
                new() { Guid = Guid.NewGuid().ToString("N"), Name = "Old", TypeFullName = W40KDHOwlTraversal.FlagBlueprint, IsLegacy = true }
            ]);
            var index = new W40KDHEtudes(null, new Dictionary<string, string>());
            index.Prepare(provider);
            Assert.Equal(Etude, Assert.Single(index.Search(available: true)));

            byte[] source = new byte[24];
            source[1] = source[11] = 2;
            var original = new Dictionary<string, W40KDHOwlScalar<int>>();
            var layout = W40KDHFlagLayout.Read(source, new(0, 1, 21), new(10, 11, 11), 45, original);
            var flags = new W40KDHFlags(original, layout);
            var rows = new List<string[]>();
            var editor = flags.Attach(rows, provider);
            Assert.Equal(Flag, Assert.Single(editor.Locked.Rows)[2]);
            editor.SetUnlocked(Etude, true);
            Assert.Empty(rows);
            editor.SetUnlocked(Flag, true);
            var cell = flags.Cell(Assert.Single(rows), 1);
            Assert.Equal(0, cell.Value);
            cell.Value = int.MinValue;
            editor.SetUnlocked(Flag, false);
            cell.Value = 10;
            Assert.Empty(rows);
            Assert.False(flags.HasChanges);
        }

        [Fact]
        public void SharedKeysCannotBeRemovedAndMalformedRecordsDisableStructuralEdits()
        {
            var types = new Dictionary<string, OwlWritableType> { [W40KDHOwlTraversal.FlagBlueprint] = new(45, [0]) };
            var writer = new W40KDHOwlObjectWriter(types, []);
            byte[] source = new byte[79];
            source[1] = source[11] = 2;
            source[18] = 1;
            source[22] = 2;
            writer.Object(W40KDHOwlTraversal.FlagBlueprint, 1234, W40KDHOwlWriter.EncodeString(Flag)).CopyTo(source, 23);
            W40KDHOwlObjectWriter.Int32(-2).CopyTo(source, 68);
            var original = new Dictionary<string, W40KDHOwlScalar<int>> { [Flag] = new(-2, 70) };
            W40KDHFlagLayout Read() => W40KDHFlagLayout.Read(source, new(0, 1, 73), new(10, 11, 63), 45, original);
            Assert.True(Read().CanRemove(Flag));
            W40KDHOwlObjectWriter.Reference(1234).CopyTo(source, 74);
            Assert.False(Read().CanRemove(Flag));
            source[22] = 3;
            Assert.Null(Read());
            source[22] = 2;
            BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(18), 2);
            Assert.Null(Read());
        }
    }
}
