using LastBlock.AI;
using LastBlock.Core;
using LastBlock.Player;
using UnityEngine;

namespace LastBlock.World
{
    /// <summary>
    /// Interactive Bed in houses/cabins allowing tactical rest to recover Energy and advance healing.
    /// </summary>
    public class BedRestInteractable : MonoBehaviour
    {
        public string GetPromptUk() => "[E] Ліжко: Відпочити 3 години (Відновлення енергії)";

        public void TrySleep(PlayerController player)
        {
            if (player == null || player.Health == null) return;

            Collider2D[] threats = Physics2D.OverlapCircleAll(transform.position, 8.5f, 1 << GameConstants.LayerInfected);
            for (int i = 0; i < threats.Length; i++)
            {
                var z = threats[i].GetComponent<ZombieAI>();
                if (z != null && !z.IsDead)
                {
                    GameEvents.RaiseToast("Небезпечно спати! Поруч чути заражених!", MoodleSeverity.Red);
                    return;
                }
            }

            if (player.Health.TotalBleedRateMlPerSec > 0.1f)
            {
                GameEvents.RaiseToast("Спочатку зупиніть відкриту кровотечу перед сном!", MoodleSeverity.Red);
                return;
            }

            player.Health.ConsumeNutrition(-14f, -18f, 65f, 8f, false);
            GameManager.Instance?.AdvanceClockByHours(3.0f);
            AudioManager.Instance?.Play2D("bandage_wrap", 0.45f, 0.8f);
            GameEvents.RaiseToast("Ви перепочили 3 години. Сили відновлено.", MoodleSeverity.Green);
        }
    }
}
