using LastBlock.Acoustics;
using LastBlock.Core;
using UnityEngine;

namespace LastBlock.World
{
    /// <summary>
    /// Defensive wooden spike trap placed in chokepoints (7 Days to Die fortification mechanic).
    /// </summary>
    public class SpikeTrapWorldObject : MonoBehaviour
    {
        public float Durability = 120f;
        private WorldCell _cell;

        public void BindCell(WorldCell cell)
        {
            _cell = cell;
            if (_cell != null) _cell.Trap = this;
        }

        public float TriggerOnInfected()
        {
            Durability -= 32f;
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayAtPosition("melee_hit", transform.position, 0.65f, 20f);
            if (AcousticSystem.Instance != null)
                AcousticSystem.Instance.EmitSound(transform.position, 7f, "Спрацювання пастки", false);

            if (Durability <= 0f)
            {
                if (_cell != null && _cell.Trap == this) _cell.Trap = null;
                Destroy(gameObject);
            }
            return 36f;
        }
    }
}
