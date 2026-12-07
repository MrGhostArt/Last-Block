using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastBlock.Core
{
    /// <summary>
    /// Unity-safe helpers. NOTE: never use the C# '??' operator with UnityEngine.Object —
    /// in the Editor GetComponent returns a "fake null" object that bypasses '??'.
    /// </summary>
    public static class UnityObjectExtensions
    {
        public static T GetOrAddComponent<T>(this GameObject go) where T : Component
        {
            T existing = go.GetComponent<T>();
            if (existing != null) return existing; // Unity overloaded '!=' handles fake-null correctly
            return go.AddComponent<T>();
        }

        public static T GetOrAddComponent<T>(this Component c) where T : Component
        {
            return c.gameObject.GetOrAddComponent<T>();
        }

        /// <summary>
        /// Cross-version wrapper supporting both Unity 6.3 and Unity 6.4+ with zero CS0618 warnings.
        /// </summary>
        public static T[] FindAllObjects<T>() where T : Object
        {
#if UNITY_6000_4_OR_NEWER
            return Object.FindObjectsByType<T>();
#else
#pragma warning disable CS0618
            return Object.FindObjectsByType<T>(FindObjectsSortMode.None);
#pragma warning restore CS0618
#endif
        }
    }
}
