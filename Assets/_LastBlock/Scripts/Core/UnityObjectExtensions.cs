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
    }
}
