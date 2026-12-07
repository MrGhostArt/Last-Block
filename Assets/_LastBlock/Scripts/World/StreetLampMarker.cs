using UnityEngine;

namespace LastBlock.World
{
    public class StreetLampMarker : MonoBehaviour
    {
        public float LightRadius = 5.2f;

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1.0f, 0.78f, 0.35f, 0.55f);
            Gizmos.DrawWireSphere(transform.position + new Vector3(0f, -0.6f, 0f), LightRadius);
        }
    }
}
