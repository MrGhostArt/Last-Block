using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastBlock.World
{
    /// <summary>
    /// Configures URP ShadowCaster2D rectangular/polygonal silhouettes at runtime for walls and buildings.
    /// </summary>
    public static class ShadowCaster2DUtility
    {
        private static readonly FieldInfo ShapePathField =
            typeof(ShadowCaster2D).GetField("m_ShapePath", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo ShapePathHashField =
            typeof(ShadowCaster2D).GetField("m_ShapePathHash", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo UseSilhouetteField =
            typeof(ShadowCaster2D).GetField("m_UseRendererSilhouette", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo CastsShadowsField =
            typeof(ShadowCaster2D).GetField("m_CastsShadows", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo SelfShadowsField =
            typeof(ShadowCaster2D).GetField("m_SelfShadows", BindingFlags.NonPublic | BindingFlags.Instance);

        public static ShadowCaster2D AttachBoxShadowCaster(GameObject target, Vector2 size, Vector2 offset = default)
        {
            var caster = target.GetComponent<ShadowCaster2D>();
            if (caster == null)
                caster = target.AddComponent<ShadowCaster2D>();

            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            Vector3[] pts =
            {
                new Vector3(offset.x - hx, offset.y - hy, 0f),
                new Vector3(offset.x - hx, offset.y + hy, 0f),
                new Vector3(offset.x + hx, offset.y + hy, 0f),
                new Vector3(offset.x + hx, offset.y - hy, 0f)
            };

            UseSilhouetteField?.SetValue(caster, false);
            CastsShadowsField?.SetValue(caster, true);
            SelfShadowsField?.SetValue(caster, false);
            ShapePathField?.SetValue(caster, pts);
            int hash = UnityEngine.Random.Range(10000, int.MaxValue);
            ShapePathHashField?.SetValue(caster, hash);
            return caster;
        }
    }
}
