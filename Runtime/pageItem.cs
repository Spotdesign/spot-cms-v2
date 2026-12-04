// pageItem.cs — only for the exceptions inside a page: something the fade should ignore, or that
// should arrive a little later. Everything else in a page needs nothing.

using UnityEngine;

namespace SpotCMS
{
    [DisallowMultipleComponent]
    public class pageItem : MonoBehaviour
    {
        [Tooltip("The fade leaves this exactly as you set it: an invisible click area (alpha 0) stays invisible, " +
                 "and anything visible stays solid until the page switches off.")]
        public bool ignore;

        [Tooltip("Extra seconds before this fades in, after the page starts to.")]
        [Min(0)] public float delay;
    }
}
