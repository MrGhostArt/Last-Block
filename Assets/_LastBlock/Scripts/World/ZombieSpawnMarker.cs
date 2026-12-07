using LastBlock.Core;
using UnityEngine;

namespace LastBlock.World
{
    public class ZombieSpawnMarker : MonoBehaviour
    {
        public bool ForceArchetype;
        public ZombieArchetype Archetype = ZombieArchetype.Walker;

        private void OnDrawGizmos()
        {
            Color c = !ForceArchetype
                ? new Color(0.88f, 0.35f, 0.25f, 0.80f)
                : Archetype switch
                {
                    ZombieArchetype.Sprinter => new Color(0.98f, 0.22f, 0.22f, 0.90f),
                    ZombieArchetype.ArmoredHazmat => new Color(0.92f, 0.82f, 0.20f, 0.90f),
                    _ => new Color(0.55f, 0.78f, 0.42f, 0.85f)
                };

            Gizmos.color = c;
            Gizmos.DrawWireSphere(transform.position, 0.38f);
            Gizmos.DrawLine(transform.position + Vector3.left * 0.25f, transform.position + Vector3.right * 0.25f);
            Gizmos.DrawLine(transform.position + Vector3.down * 0.25f, transform.position + Vector3.up * 0.25f);
        }
    }
}
