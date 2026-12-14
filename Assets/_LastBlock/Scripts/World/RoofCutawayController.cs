using System.Collections.Generic;
using UnityEngine;

namespace LastBlock.World
{
    /// <summary>
    /// Implements Roof Cutaways (Lab 1 Slide 7 & Lab 3 Slide 03/08):
    /// Solid roof sprite when outside; smooth fade to Alpha = 0 upon stepping through a doorway!
    /// </summary>
    public class RoofCutawayController : MonoBehaviour
    {
        public int BuildingId;
        public string BuildingNameUk;
        private readonly List<SpriteRenderer> _roofRenderers = new List<SpriteRenderer>();
        private float _currentAlpha = 1f;
        private bool _playerInside;
        private bool _playerPeeking;

        public bool IsPlayerInside => _playerInside;
        public bool IsPlayerPeeking => _playerPeeking;
        public bool IsRoofRevealed => _playerInside || _playerPeeking;
        public float CurrentAlpha => _currentAlpha;

        public void RegisterRoofTileRenderer(SpriteRenderer sr)
        {
            if (sr != null && !_roofRenderers.Contains(sr))
                _roofRenderers.Add(sr);
        }

        public void SetPlayerInside(bool inside, bool instant = false)
        {
            SetRevealed(inside, false, instant);
        }

        public void SetRevealed(bool inside, bool peeking, bool instant = false)
        {
            _playerInside = inside;
            _playerPeeking = !inside && peeking;
            if (instant)
            {
                _currentAlpha = IsRoofRevealed ? 0f : 1f;
                ApplyAlpha(_currentAlpha);
            }
        }

        private void Update()
        {
            float target = IsRoofRevealed ? 0f : 1f;
            if (Mathf.Approximately(_currentAlpha, target)) return;

            _currentAlpha = Mathf.MoveTowards(_currentAlpha, target, Time.deltaTime * 6.5f);
            ApplyAlpha(_currentAlpha);
        }

        private void ApplyAlpha(float alpha)
        {
            for (int i = 0; i < _roofRenderers.Count; i++)
            {
                var sr = _roofRenderers[i];
                if (sr == null) continue;
                Color c = sr.color;
                c.a = alpha;
                sr.color = c;
                sr.enabled = alpha > 0.01f;
            }
        }
    }
}
