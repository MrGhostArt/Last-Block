using LastBlock.Core;
using UnityEngine;

namespace LastBlock.World
{
    /// <summary>
    /// Dynamic Y-Sorting depth controller (Lab 1 Slide 8: Pivot Y determines overlap priority).
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class YSortRenderer : MonoBehaviour
    {
        public int SortingOffset;
        public bool IsStaticProp;

        private SpriteRenderer _sr;
        private bool _appliedOnce;

        private void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
            if (_sr != null && string.IsNullOrEmpty(_sr.sortingLayerName))
                _sr.sortingLayerName = GameConstants.SortEntities;
            UpdateSortOrder();
        }

        private void LateUpdate()
        {
            if (IsStaticProp && _appliedOnce) return;
            UpdateSortOrder();
        }

        public void UpdateSortOrder()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) return;
            _sr.sortingOrder = Mathf.RoundToInt(-transform.position.y * 100f) + SortingOffset;
            _appliedOnce = true;
        }
    }
}
