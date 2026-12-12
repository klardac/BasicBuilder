using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Object ids that compile on every Unity 6 version: GetInstanceID is an error from 6000.6 on.</summary>
    static class Ids
    {
        /// <summary>A number that tells this object apart from the others in this editor session.</summary>
        public static int Of(Object o) => o.GetHashCode();

        /// <summary>True while the asset preview of <paramref name="o"/> is still being made.</summary>
        public static bool PreviewLoading(Object o) =>
#if UNITY_6000_3_OR_NEWER
            AssetPreview.IsLoadingAssetPreview(o.GetEntityId());
#else
            AssetPreview.IsLoadingAssetPreview(o.GetInstanceID());
#endif
    }
}
