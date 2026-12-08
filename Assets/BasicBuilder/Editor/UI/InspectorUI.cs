using UnityEditor;

namespace BasicBuilder.EditorTools
{
    /// <summary>Inspector helpers: a remembered "Advanced" foldout per part type, so the everyday settings come first.</summary>
    internal static class InspectorUI
    {
        public static bool Advanced(string key)
        {
            string k = "BasicBuilder.Advanced." + key;
            bool open = SessionState.GetBool(k, false);
            bool now = EditorGUILayout.Foldout(open, "Advanced", true);
            if (now != open) SessionState.SetBool(k, now);
            return now;
        }
    }
}
