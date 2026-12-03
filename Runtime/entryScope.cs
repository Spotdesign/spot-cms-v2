// entryScope.cs — marks the object showing one collection entry. Added at runtime by collectionNode;
// nodes underneath read their fields from that entry instead of from a page.

using UnityEngine;

namespace SpotCMS
{
    [AddComponentMenu("")] // never added by hand
    public sealed class entryScope : MonoBehaviour
    {
        private collectionNode _owner;

        /// <summary>Position of the entry in the collection.</summary>
        public int Index { get; internal set; }

        private ContentItem Item => _owner.Field.Item(Index);
        public string EntryName => Item.Name;

        /// <summary>The entry field a component inside this object binds to.</summary>
        public ContentField Field(Component node) => Item.Field(page.EntryField(transform, node));

        /// <summary>The nearest entry above (or on) a node, or null outside any collection.</summary>
        public static entryScope Of(Transform t) => t.GetComponentInParent<entryScope>(true);

        internal static entryScope Add(GameObject on, collectionNode owner, int index)
        {
            var scope = on.AddComponent<entryScope>();
            scope._owner = owner;
            scope.Index = index;
            return scope;
        }
    }
}
