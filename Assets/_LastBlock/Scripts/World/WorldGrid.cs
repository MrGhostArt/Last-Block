using LastBlock.Core;
using UnityEngine;

namespace LastBlock.World
{
    public class WorldCell
    {
        public SurfaceType Surface = SurfaceType.Grass;
        public bool IsWall;
        public bool IsLowProp;   // Furniture / cars / barrels: blocks movement, NOT FoV vision!
        public bool IsWater;     // River / lake cells: slow wading movement, allows FoV vision & bullets!
        public bool IsDeepWater; // Deep river/lake channel: extra slow wading & faster soaking
        public bool BlocksVision;
        public int BuildingId = -1; // -1 = outdoors
        public bool IsExplored;
        public DoorAndWindowInteractable Portal;
        public SpikeTrapWorldObject Trap;

        public bool IsWalkableForPlayer
        {
            get
            {
                if (IsWall || IsLowProp) return false;
                if (Portal != null) return Portal.CanPlayerPassThrough;
                return true;
            }
        }

        public bool CanPlaceDeployable => IsWalkableForPlayer && !IsWater && Portal == null && Trap == null;

        public bool CurrentlyBlocksVision
        {
            get
            {
                if (IsWall) return true;
                if (Portal != null) return Portal.BlocksVision;
                return BlocksVision;
            }
        }
    }

    /// <summary>
    /// Authoritative 32x32 logical spatial grid backing Tilemaps, FoV raycasts, Acoustics, Roof Cutaways, and A* AI.
    /// </summary>
    public class WorldGrid
    {
        public int Width { get; }
        public int Height { get; }
        private readonly WorldCell[,] _cells;

        public WorldGrid(int width, int height)
        {
            Width = Mathf.Max(8, width);
            Height = Mathf.Max(8, height);
            _cells = new WorldCell[Width, Height];
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    _cells[x, y] = new WorldCell();
                }
            }
        }

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public WorldCell GetCell(int x, int y)
        {
            if (!InBounds(x, y)) return null;
            return _cells[x, y];
        }

        public Vector2Int WorldToCell(Vector2 worldPos)
        {
            return new Vector2Int(Mathf.FloorToInt(worldPos.x), Mathf.FloorToInt(worldPos.y));
        }

        public Vector2 CellToWorldCenter(int x, int y)
        {
            return new Vector2(x + 0.5f, y + 0.5f);
        }

        public WorldCell GetCellAtWorld(Vector2 worldPos)
        {
            var c = WorldToCell(worldPos);
            return GetCell(c.x, c.y);
        }

        public SurfaceType GetSurfaceAtWorld(Vector2 worldPos)
        {
            var cell = GetCellAtWorld(worldPos);
            return cell != null ? cell.Surface : SurfaceType.Grass;
        }

        public int GetBuildingIdAtWorld(Vector2 worldPos)
        {
            var cell = GetCellAtWorld(worldPos);
            return cell != null ? cell.BuildingId : -1;
        }

        /// <summary>
        /// Fast Bresenham/DDA grid line-of-sight check between two world positions.
        /// </summary>
        public bool HasLineOfSight(Vector2 from, Vector2 to)
        {
            float dist = Vector2.Distance(from, to);
            if (dist < 0.25f) return true;

            int steps = Mathf.CeilToInt(dist * 3.5f);
            Vector2Int startCell = WorldToCell(from);
            Vector2Int endCell = WorldToCell(to);

            for (int i = 1; i < steps; i++)
            {
                float t = i / (float)steps;
                Vector2 sample = Vector2.Lerp(from, to, t);
                Vector2Int sc = WorldToCell(sample);
                if (sc == startCell || sc == endCell) continue;
                var cell = GetCell(sc.x, sc.y);
                if (cell == null || cell.CurrentlyBlocksVision)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Casts a vision ray from origin along direction up to maxDistance, returning exact hit distance.
        /// </summary>
        public float CastVisionRay(Vector2 origin, Vector2 dirNormalized, float maxDistance)
        {
            const float stepSize = 0.14f;
            int maxSteps = Mathf.CeilToInt(maxDistance / stepSize);
            Vector2Int startCell = WorldToCell(origin);
            var originCell = GetCell(startCell.x, startCell.y);
            if (originCell != null) originCell.IsExplored = true;

            for (int i = 1; i <= maxSteps; i++)
            {
                float d = Mathf.Min(i * stepSize, maxDistance);
                Vector2 p = origin + dirNormalized * d;
                Vector2Int c = WorldToCell(p);
                if (c != startCell)
                {
                    var cell = GetCell(c.x, c.y);
                    if (cell == null || cell.CurrentlyBlocksVision)
                    {
                        if (cell != null) cell.IsExplored = true;
                        return Mathf.Min(maxDistance, d + 0.36f);
                    }
                    cell.IsExplored = true;
                }
            }
            return maxDistance;
        }
    }
}
