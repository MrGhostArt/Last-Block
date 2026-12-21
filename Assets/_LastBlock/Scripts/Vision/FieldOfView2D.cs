using LastBlock.Core;
using LastBlock.World;
using UnityEngine;

namespace LastBlock.Vision
{
    /// <summary>
    /// Real-time 2D Raycast Field of View (90 degree cone + close awareness ring) & Fog of War mesh.
    /// Directly implements Lab 1 Slide 5 & Lab 3 Slide 07/08 ('Raycast FoV 90°', blind spot behind back & walls).
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class FieldOfView2D : MonoBehaviour
    {
        public const int TotalRays360 = 256;
        private const float OuterFogRadius = 46f;
        private const float FeatherWidth = 0.92f;

        private Mesh _fogMesh;
        private Vector3[] _vertices;
        private Color[] _colors;
        private int[] _triangles;
        private float[] _rayHitDistances;

        private WorldGrid _grid;
        private Transform _viewer;
        private Vector2 _aimDirection = Vector2.right;
        private float _activeViewDistance = GameConstants.FovViewDistance;
        private float _activeFovAngle = GameConstants.FovDayAngleDegrees;

        public float CurrentFovAngle => _activeFovAngle;
        public float CurrentViewDistance => _activeViewDistance;

        private void Awake()
        {
            InitializeFogMesh();
        }

        private void InitializeFogMesh()
        {
            var mf = GetComponent<MeshFilter>();
            var mr = GetComponent<MeshRenderer>();

            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            var mat = new Material(shader);
            mr.sharedMaterial = mat;
            mr.sortingLayerName = GameConstants.SortFogOfWar;
            mr.sortingOrder = 100;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            // 3 concentric rings of (TotalRays360 + 1) vertices:
            // Ring 0: exact raycast hit edge (alpha = 0, crisp clear vision boundary)
            // Ring 1: feathered transition edge (alpha = 0.90)
            // Ring 2: outer viewport shroud (alpha = 0.92)
            int ringVerts = TotalRays360 + 1;
            _vertices = new Vector3[ringVerts * 3];
            _colors = new Color[ringVerts * 3];
            _triangles = new int[TotalRays360 * 2 * 6]; // 2 quads per angular slice * 6 indices
            _rayHitDistances = new float[ringVerts];

            // Deep linear-space charcoal-black so blind spots stay darker than night ambient in Unity 6 Linear space!
            Color clearFog = new Color(0.003f, 0.004f, 0.006f, 0.0f);
            Color midFog = new Color(0.003f, 0.004f, 0.006f, 0.84f);
            Color deepFog = new Color(0.002f, 0.003f, 0.005f, 0.94f);

            for (int i = 0; i < ringVerts; i++)
            {
                _colors[i] = clearFog;
                _colors[ringVerts + i] = midFog;
                _colors[ringVerts * 2 + i] = deepFog;
            }

            int t = 0;
            for (int i = 0; i < TotalRays360; i++)
            {
                int r0A = i;
                int r0B = i + 1;
                int r1A = ringVerts + i;
                int r1B = ringVerts + i + 1;
                int r2A = ringVerts * 2 + i;
                int r2B = ringVerts * 2 + i + 1;

                // Feather quad (Ring 0 -> Ring 1)
                _triangles[t++] = r0A; _triangles[t++] = r1A; _triangles[t++] = r1B;
                _triangles[t++] = r0A; _triangles[t++] = r1B; _triangles[t++] = r0B;

                // Outer shroud quad (Ring 1 -> Ring 2)
                _triangles[t++] = r1A; _triangles[t++] = r2A; _triangles[t++] = r2B;
                _triangles[t++] = r1A; _triangles[t++] = r2B; _triangles[t++] = r1B;
            }

            _fogMesh = new Mesh { name = "RaycastFoV90_InverseFogMesh" };
            _fogMesh.MarkDynamic();
            _fogMesh.vertices = _vertices;
            _fogMesh.colors = _colors;
            _fogMesh.triangles = _triangles;
            _fogMesh.bounds = new Bounds(Vector3.zero, new Vector3(200f, 200f, 10f));
            mf.sharedMesh = _fogMesh;
        }

        public void Bind(WorldGrid grid, Transform viewer)
        {
            _grid = grid;
            _viewer = viewer;
        }

        public void SetVisionParameters(Vector2 aimDir, float viewDistance, float fovAngleDegrees = -1f)
        {
            if (aimDir.sqrMagnitude > 0.001f)
                _aimDirection = aimDir.normalized;
            _activeViewDistance = Mathf.Clamp(viewDistance, 4f, 22f);
            if (fovAngleDegrees > 0f)
                _activeFovAngle = Mathf.Clamp(fovAngleDegrees, 50f, 175f);
        }

        private void LateUpdate()
        {
            if (_viewer == null) return;
            transform.position = _viewer.position;
            transform.rotation = Quaternion.identity;
            RebuildFovGeometry(_viewer.position);
        }

        public void RebuildFovGeometry(Vector2 origin)
        {
            if (_fogMesh == null) InitializeFogMesh();

            float aimAngleDeg = Mathf.Atan2(_aimDirection.y, _aimDirection.x) * Mathf.Rad2Deg;
            float halfCone = _activeFovAngle * 0.5f;
            int ringVerts = TotalRays360 + 1;

            for (int i = 0; i <= TotalRays360; i++)
            {
                float worldAngleDeg = (i / (float)TotalRays360) * 360f;
                float deltaAngle = Mathf.Abs(Mathf.DeltaAngle(worldAngleDeg, aimAngleDeg));

                // Smooth shoulder blend within 4 degrees of the 90° cone edge
                float maxRange;
                if (deltaAngle <= halfCone)
                {
                    maxRange = _activeViewDistance;
                }
                else if (deltaAngle <= halfCone + 4f)
                {
                    float k = (deltaAngle - halfCone) / 4f;
                    maxRange = Mathf.Lerp(_activeViewDistance, GameConstants.CloseSixthSenseRadius, k);
                }
                else
                {
                    maxRange = GameConstants.CloseSixthSenseRadius;
                }

                float rad = worldAngleDeg * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));

                float hitDist = CastCombinedRay(origin, dir, maxRange);
                _rayHitDistances[i] = hitDist;

                Vector2 localInner = dir * hitDist;
                Vector2 localFeather = dir * (hitDist + FeatherWidth);
                Vector2 localOuter = dir * OuterFogRadius;

                _vertices[i] = new Vector3(localInner.x, localInner.y, 0f);
                _vertices[ringVerts + i] = new Vector3(localFeather.x, localFeather.y, 0f);
                _vertices[ringVerts * 2 + i] = new Vector3(localOuter.x, localOuter.y, 0f);
            }

            _fogMesh.vertices = _vertices;
        }

        private float CastCombinedRay(Vector2 origin, Vector2 dir, float maxDist)
        {
            float dist = maxDist;

            RaycastHit2D physHit = Physics2D.Raycast(origin, dir, maxDist, GameConstants.VisionBlockerMask);
            if (physHit.collider != null)
            {
                // Extend slightly into the 1-tile wall face so brick/concrete walls are visible instead of blacked out
                dist = Mathf.Min(dist, physHit.distance + 0.44f);
            }

            if (_grid != null)
            {
                float gridDist = _grid.CastVisionRay(origin, dir, dist);
                dist = Mathf.Min(dist, gridDist);
            }

            return dist;
        }

        /// <summary>
        /// Exact check whether a dynamic world object (e.g., Infected zombie) is inside the player's 90° Raycast FoV
        /// or immediate sixth-sense proximity. Objects behind the player or behind walls return false!
        /// </summary>
        public bool IsWorldPointVisible(Vector2 targetPos)
        {
            if (_viewer == null) return true;
            Vector2 origin = _viewer.position;
            Vector2 toTarget = targetPos - origin;
            float dist = toTarget.magnitude;

            if (dist <= GameConstants.CloseSixthSenseRadius + 0.15f)
            {
                return _grid == null || _grid.HasLineOfSight(origin, targetPos);
            }

            if (dist > _activeViewDistance)
                return false;

            float angleToTarget = Vector2.Angle(_aimDirection, toTarget);
            if (angleToTarget > _activeFovAngle * 0.5f + 2f)
                return false;

            if (Physics2D.Raycast(origin, toTarget.normalized, dist - 0.25f, GameConstants.VisionBlockerMask).collider != null)
                return false;

            return _grid == null || _grid.HasLineOfSight(origin, targetPos);
        }
    }
}
