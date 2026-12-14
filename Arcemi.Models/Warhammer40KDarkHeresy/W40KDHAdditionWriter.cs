using System;
using System.Collections.Generic;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHAdditionWriter<T>(
        Func<IEnumerable<T>, IReadOnlyList<IBlueprintMetadataEntry>> getEntries,
        Func<string, T> add) : GameModelCollectionWriter<T>
    {
        public override bool IsRemoveEnabled => false;
        public override T Add(AddCollectionItemArgs args) => add(args.Blueprint);
        public override T Insert(int index, AddCollectionItemArgs args) => Add(args);
        public override void Remove(RemoveCollectionItemArgs<T> args) => throw new NotSupportedException();
        public override IReadOnlyList<IBlueprintMetadataEntry> GetAvailableEntries(IEnumerable<T> current) => getEntries(current);

        internal static IBlueprintMetadataEntry Metadata(string id, string name, BlueprintType type)
        {
            var entry = new BlueprintMetadataEntry { Guid = id, Name = name, TypeFullName = type.FullName };
            var setup = (IBlueprintMetadataEntrySetup)entry;
            setup.Type = type;
            setup.Name = new BlueprintName(type, name, name);
            return entry;
        }
    }
}
