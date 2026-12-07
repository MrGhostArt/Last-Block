using UnityEngine;

namespace LastBlock.World
{
    public class PlayerSpawnMarker : MonoBehaviour
    {
        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.25f, 0.95f, 0.85f, 0.92f);
            Gizmos.DrawWireSphere(transform.position, 0.45f);
            Gizmos.DrawSphere(transform.position, 0.14f);
#if UNITY_EDITOR
            UnityEditor.Handles.Label(transform.position + new Vector3(-0.6f, 0.75f, 0f), "СТАРТ ГРАВЦЯ");
#endif
        }
    }
}
