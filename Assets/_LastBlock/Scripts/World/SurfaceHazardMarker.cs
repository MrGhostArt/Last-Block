using LastBlock.Core;
using UnityEngine;

namespace LastBlock.World
{
    public class SurfaceHazardMarker : MonoBehaviour
    {
        public SurfaceType HazardSurface = SurfaceType.BrokenGlass;

        private void OnDrawGizmos()
        {
            Gizmos.color = HazardSurface == SurfaceType.BrokenGlass
                ? new Color(0.95f, 0.32f, 0.24f, 0.55f)
                : new Color(0.28f, 0.62f, 0.95f, 0.45f);
            Gizmos.DrawWireCube(transform.position, new Vector3(0.92f, 0.92f, 0.02f));
        }
    }
}
