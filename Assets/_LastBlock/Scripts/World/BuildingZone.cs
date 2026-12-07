using System.Collections.Generic;
using UnityEngine;

namespace LastBlock.World
{
    /// <summary>
    /// Marks a building footprint in Scene View so roofs, roof-cutaways, interior ceiling lights,
    /// and refrigerator/generator BuildingId links are generated automatically without placing roof tiles by hand.
    /// </summary>
    public class BuildingZone : MonoBehaviour
    {
        public int BuildingId;
        public string BuildingNameUk = "Житловий будинок";
        public string LocationCategory = "Residential";
        public RoofStyleType RoofStyle = RoofStyleType.Shingles;
        public bool SpawnInteriorLight = true;
        public Vector2Int SizeTiles = new Vector2Int(12, 10);
        public List<RectInt> ExtraLocalRects = new List<RectInt>();

        public Vector2Int OriginTile => new Vector2Int(
            Mathf.RoundToInt(transform.position.x),
            Mathf.RoundToInt(transform.position.y));

        public List<RectInt> GetWorldRects()
        {
            var list = new List<RectInt>(1 + ExtraLocalRects.Count);
            Vector2Int origin = OriginTile;
            int w = Mathf.Max(2, SizeTiles.x);
            int h = Mathf.Max(2, SizeTiles.y);
            list.Add(new RectInt(origin.x, origin.y, w, h));

            for (int i = 0; i < ExtraLocalRects.Count; i++)
            {
                var r = ExtraLocalRects[i];
                if (r.width > 0 && r.height > 0)
                    list.Add(new RectInt(origin.x + r.x, origin.y + r.y, r.width, r.height));
            }
            return list;
        }

        public RectInt GetCombinedBounds()
        {
            var rects = GetWorldRects();
            int xMin = rects[0].xMin, yMin = rects[0].yMin, xMax = rects[0].xMax, yMax = rects[0].yMax;
            for (int i = 1; i < rects.Count; i++)
            {
                if (rects[i].xMin < xMin) xMin = rects[i].xMin;
                if (rects[i].yMin < yMin) yMin = rects[i].yMin;
                if (rects[i].xMax > xMax) xMax = rects[i].xMax;
                if (rects[i].yMax > yMax) yMax = rects[i].yMax;
            }
            return new RectInt(xMin, yMin, xMax - xMin, yMax - yMin);
        }

        public bool ContainsCell(int x, int y)
        {
            var rects = GetWorldRects();
            for (int i = 0; i < rects.Count; i++)
                if (rects[i].Contains(new Vector2Int(x, y))) return true;
            return false;
        }

        public string GetRoofSpritePath()
        {
            return RoofStyle switch
            {
                RoofStyleType.Concrete => "Tiles/roof_concrete",
                RoofStyleType.Metal => "Tiles/roof_metal",
                RoofStyleType.Shingles => "Tiles/roof_shingles",
                _ => string.Empty
            };
        }

        private void OnDrawGizmos()
        {
            var rects = GetWorldRects();
            Color fill = new Color(0.32f, 0.78f, 0.45f, 0.08f);
            Color wire = new Color(0.38f, 0.90f, 0.52f, 0.78f);

            for (int i = 0; i < rects.Count; i++)
            {
                var r = rects[i];
                Vector3 center = new Vector3(r.x + r.width * 0.5f, r.y + r.height * 0.5f, 0f);
                Vector3 size = new Vector3(r.width, r.height, 0.05f);
                Gizmos.color = fill;
                Gizmos.DrawCube(center, size);
                Gizmos.color = wire;
                Gizmos.DrawWireCube(center, size);
            }

#if UNITY_EDITOR
            var bounds = GetCombinedBounds();
            var style = new GUIStyle(UnityEditor.EditorStyles.boldLabel)
            {
                normal = { textColor = new Color(0.65f, 1f, 0.72f, 1f) },
                fontSize = 11
            };
            UnityEditor.Handles.Label(
                new Vector3(bounds.xMin + 0.3f, bounds.yMax - 0.2f, 0f),
                $"[#{BuildingId}] {BuildingNameUk} ({RoofStyle})",
                style);
#endif
        }
    }
}
