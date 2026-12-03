// StableId.cs — how a CMS component is identified, in three layers: a hidden id that never changes,
// a handle (the key scripts use; editable on purpose) and a label for editors. Export Content issues
// the first two (Editor/StableIds.cs, Editor/CmsHandles.cs).

namespace SpotCMS
{
    [System.Serializable]
    public sealed class StableId
    {
        public string id = "";
        /// <summary>Which object the id was issued to, so that a duplicate can be told from the original.</summary>
        public string owner = "";
    }

    public interface IHasStableId
    {
        StableId Stable { get; }
        string Handle { get; set; }
        string Label { get; }
    }
}
