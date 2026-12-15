using System.Collections.Generic;
using LastBlock.World;
using UnityEngine;

namespace LastBlock.AI
{
    /// <summary>
    /// Lightweight 8-directional A* pathfinder over the 32x32 WorldGrid supporting chokepoints and destructible barricades.
    /// </summary>
    public static class GridPathfinder2D
    {
        private struct NodeRecord
        {
            public Vector2Int Pos;
            public float FScore;
        }

        private static readonly Vector2Int[] Neighbors =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
            new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1)
        };

        public static bool TryFindPath(
            WorldGrid grid,
            Vector2 startWorld,
            Vector2 targetWorld,
            List<Vector2> outWaypoints,
            int maxIterations = 950)
        {
            outWaypoints.Clear();
            if (grid == null) return false;

            Vector2Int start = grid.WorldToCell(startWorld);
            Vector2Int goal = grid.WorldToCell(targetWorld);

            if (!grid.InBounds(start.x, start.y) || !grid.InBounds(goal.x, goal.y))
                return false;

            if (start == goal)
            {
                outWaypoints.Add(targetWorld);
                return true;
            }

            // Direct LOS shortcut when unobstructed
            if (Vector2.Distance(startWorld, targetWorld) < 6f && IsDirectWalkClear(grid, startWorld, targetWorld))
            {
                outWaypoints.Add(targetWorld);
                return true;
            }

            var open = new List<NodeRecord>(64);
            var gScore = new Dictionary<Vector2Int, float>(128);
            var cameFrom = new Dictionary<Vector2Int, Vector2Int>(128);
            var closed = new HashSet<Vector2Int>();

            gScore[start] = 0f;
            open.Add(new NodeRecord { Pos = start, FScore = Heuristic(start, goal) });

            Vector2Int closestNode = start;
            float closestDist = Heuristic(start, goal);
            int iter = 0;

            while (open.Count > 0 && iter++ < maxIterations)
            {
                // Pop lowest FScore
                int bestIdx = 0;
                for (int i = 1; i < open.Count; i++)
                {
                    if (open[i].FScore < open[bestIdx].FScore)
                        bestIdx = i;
                }
                Vector2Int current = open[bestIdx].Pos;
                open.RemoveAt(bestIdx);

                if (current == goal)
                {
                    ReconstructPath(grid, cameFrom, current, outWaypoints);
                    return true;
                }

                if (!closed.Add(current)) continue;

                float currentG = gScore[current];

                for (int d = 0; d < Neighbors.Length; d++)
                {
                    Vector2Int dir = Neighbors[d];
                    Vector2Int next = current + dir;
                    if (closed.Contains(next) || !grid.InBounds(next.x, next.y))
                        continue;

                    var cell = grid.GetCell(next.x, next.y);
                    if (cell == null || cell.IsWall || cell.IsLowProp)
                        continue;

                    // Prevent diagonal corner-cutting across solid walls/doors
                    bool isDiag = dir.x != 0 && dir.y != 0;
                    if (isDiag)
                    {
                        var sideA = grid.GetCell(current.x + dir.x, current.y);
                        var sideB = grid.GetCell(current.x, current.y + dir.y);
                        if (sideA == null || sideB == null || !sideA.IsWalkableForPlayer || !sideB.IsWalkableForPlayer)
                            continue;
                    }

                    float stepCost = isDiag ? 1.414f : 1.0f;
                    if (cell.IsWater)
                    {
                        // Zombies strongly prefer wooden bridges and dry ground, but can slowly wade after survivors
                        stepCost += cell.IsDeepWater ? 6.0f : 3.5f;
                    }
                    if (cell.Portal != null)
                    {
                        if (!cell.Portal.CanPlayerPassThrough)
                        {
                            // Zombies prefer open entrances; closed intact windows have higher detour cost than doors
                            float baseClosedCost = cell.Portal.IsWindow ? 12.0f : 5.5f;
                            stepCost += baseClosedCost + cell.Portal.BarricadeTier * 9.0f;
                        }
                        else if (cell.Portal.IsWindow)
                        {
                            // Clambering across an open/broken window sill is slow, so prefer nearby doorways
                            stepCost += cell.Portal.IsGlassBroken ? 4.2f : 3.2f;
                        }
                    }

                    float tentativeG = currentG + stepCost;
                    if (!gScore.TryGetValue(next, out float prevG) || tentativeG < prevG)
                    {
                        cameFrom[next] = current;
                        gScore[next] = tentativeG;
                        float h = Heuristic(next, goal);
                        open.Add(new NodeRecord { Pos = next, FScore = tentativeG + h });

                        if (h < closestDist)
                        {
                            closestDist = h;
                            closestNode = next;
                        }
                    }
                }
            }

            if (closestNode != start)
            {
                ReconstructPath(grid, cameFrom, closestNode, outWaypoints);
                return outWaypoints.Count > 0;
            }
            return false;
        }

        private static bool IsDirectWalkClear(WorldGrid grid, Vector2 from, Vector2 to)
        {
            int steps = Mathf.CeilToInt(Vector2.Distance(from, to) * 3f);
            for (int i = 1; i <= steps; i++)
            {
                Vector2 p = Vector2.Lerp(from, to, i / (float)steps);
                var c = grid.GetCellAtWorld(p);
                if (c == null || !c.IsWalkableForPlayer || c.IsWater) return false;
            }
            return true;
        }

        private static float Heuristic(Vector2Int a, Vector2Int b)
        {
            return Vector2Int.Distance(a, b);
        }

        private static void ReconstructPath(
            WorldGrid grid,
            Dictionary<Vector2Int, Vector2Int> cameFrom,
            Vector2Int current,
            List<Vector2> outWaypoints)
        {
            var rev = new List<Vector2>();
            Vector2Int c = current;
            while (cameFrom.TryGetValue(c, out var parent))
            {
                rev.Add(grid.CellToWorldCenter(c.x, c.y));
                c = parent;
            }
            rev.Reverse();
            outWaypoints.AddRange(rev);
        }
    }
}
