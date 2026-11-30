using LastBlock.Core;
using UnityEngine;

namespace LastBlock.World
{
    /// <summary>
    /// Attaches soft grounding contact shadows and warm volumetric light halos to 2D sprites
    /// so characters, zombies, vehicles, trees, and props sit naturally in the world.
    /// </summary>
    public static class ContactShadowUtility
    {
        public static SpriteRenderer AttachShadow(
            Transform parent,
            Vector2 localOffset,
            Vector2 scale,
            float alpha = 0.52f,
            int sortingOrder = 0)
        {
            if (parent == null) return null;

            var existing = parent.Find("ContactShadow");
            GameObject go = existing != null ? existing.gameObject : new GameObject("ContactShadow");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(localOffset.x, localOffset.y, 0f);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = new Vector3(scale.x, scale.y, 1f);

            var sr = go.GetComponent<SpriteRenderer>();
            if (sr == null) sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite("Entities/fx_shadow_soft", new Vector2(0.5f, 0.5f), 64f);
            sr.sortingLayerName = GameConstants.SortShadows;
            sr.sortingOrder = sortingOrder;
            sr.color = new Color(0f, 0f, 0f, alpha);
            return sr;
        }

        public static SpriteRenderer AttachLightHalo(
            Transform parent,
            Vector2 localOffset,
            float worldDiameter,
            Color tint,
            string sortingLayer = GameConstants.SortProjectiles,
            int sortingOrder = 5)
        {
            if (parent == null) return null;

            var existing = parent.Find("VolumetricHalo");
            GameObject go = existing != null ? existing.gameObject : new GameObject("VolumetricHalo");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(localOffset.x, localOffset.y, 0f);
            go.transform.localScale = new Vector3(worldDiameter, worldDiameter, 1f);

            var sr = go.GetComponent<SpriteRenderer>();
            if (sr == null) sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite("Entities/fx_light_halo", new Vector2(0.5f, 0.5f), 64f);
            sr.sortingLayerName = sortingLayer;
            sr.sortingOrder = sortingOrder;
            sr.color = tint;
            return sr;
        }
    }
}
