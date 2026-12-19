namespace Arcemi.Models
{
    public class FlagsContainerModel : RefModel
    {
        public FlagsContainerModel(ModelDataAccessor accessor) : base(accessor)
        {
        }

        private JsonGameStateFlags _editor;

        public GameDataTable FlagTable(BlueprintProvider provider)
        {
            _editor ??= new JsonGameStateFlags(Items);
            return _editor.Open(provider);
        }

        public ListAccessor<KeyValuePairModel<int>> Items => A.List("m_UnlockedFlags", a => new KeyValuePairModel<int>(a));
    }
}