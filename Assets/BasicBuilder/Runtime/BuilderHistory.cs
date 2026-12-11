using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>The scene's list of large Basic Builder operations (bake, rebuilding a house...), kept with the scene.</summary>
    [AddComponentMenu("")]
    public sealed class BuilderHistory : MonoBehaviour
    {
        [System.Serializable]
        internal struct Entry
        {
            public string name;
            public string target;
            public string time;
            /// <summary>The backup saved before it (a prefab), or empty.</summary>
            public string backup;
            /// <summary>The undo step before it, while this editor session lasts.</summary>
            public int undoGroup;
            public string session;
        }

        [SerializeField, Tooltip("The operations, oldest first.")] internal List<Entry> entries = new List<Entry>();
    }
}
