using LastBlock.Core;
using UnityEngine;

namespace LastBlock.Player
{
    /// <summary>
    /// Smooth top-down pixel-art tactical camera with cursor look-ahead, Perlin trauma shake,
    /// directional gunshot recoil kick, Ctrl+Scroll zoom, and live Sector-7D flyover behind Main Menu.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class TopDownCameraFollow : MonoBehaviour
    {
        public static TopDownCameraFollow Instance { get; private set; }

        public Transform Target;
        public float SmoothSpeed = 9.0f;
        public float CursorLookAheadWeight = 0.15f;
        public float MaxLookAheadOffset = 2.3f;
        public float DefaultOrthoSize = 7.2f;

        private Camera _cam;
        private float _trauma;
        private Vector2 _recoilOffset;
        private float _targetOrthoSize;

        private void Awake()
        {
            Instance = this;
            _cam = GetComponent<Camera>();
            _cam.orthographic = true;
            _targetOrthoSize = DefaultOrthoSize;
            _cam.orthographicSize = DefaultOrthoSize;
            _cam.backgroundColor = new Color(0.025f, 0.032f, 0.040f, 1f);
            _cam.transparencySortMode = TransparencySortMode.CustomAxis;
            _cam.transparencySortAxis = new Vector3(0f, 1f, 0f);
        }

        public void AddTrauma(float amount)
        {
            _trauma = Mathf.Clamp01(_trauma + amount);
        }

        public void AddRecoilKick(Vector2 shotDirection, float impulse = 0.14f)
        {
            _recoilOffset -= shotDirection.normalized * impulse;
            _recoilOffset = Vector2.ClampMagnitude(_recoilOffset, 0.42f);
            AddTrauma(impulse * 1.45f);
        }

        private void LateUpdate()
        {
            float udt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            var gm = GameManager.Instance;

            // Cinematic live drone flyover over Sector-7D crossroads when sitting on the Main Menu!
            bool menuFlyover = gm != null && !gm.IsGameRunning &&
                               (gm.Player == null || gm.Player.Health == null || !gm.Player.Health.IsDead);
            if (menuFlyover)
            {
                float t = Time.unscaledTime * 0.18f;
                Vector3 orbitPos = new Vector3(
                    44.0f + Mathf.Cos(t) * 9.5f,
                    44.0f + Mathf.Sin(t * 0.8f) * 7.5f,
                    -10f);
                transform.position = Vector3.Lerp(transform.position, orbitPos, udt * 2.2f);
                _cam.orthographicSize = Mathf.Lerp(_cam.orthographicSize, 8.6f, udt * 2.5f);
                return;
            }

            if (Target == null) return;

            Vector2 targetPos = Target.position;
            Vector3 mouseScreen = Input.mousePosition;
            mouseScreen.z = -transform.position.z;
            Vector2 mouseWorld = _cam.ScreenToWorldPoint(mouseScreen);

            Vector2 offset = (mouseWorld - targetPos) * CursorLookAheadWeight;
            if (offset.magnitude > MaxLookAheadOffset)
                offset = offset.normalized * MaxLookAheadOffset;

            // Decay trauma & directional recoil
            _trauma = Mathf.MoveTowards(_trauma, 0f, udt * 2.1f);
            _recoilOffset = Vector2.Lerp(_recoilOffset, Vector2.zero, udt * 14f);

            float shakeMag = _trauma * _trauma * 0.36f;
            float seedT = Time.unscaledTime * 34f;
            Vector2 shakeOffset = shakeMag > 0.0005f
                ? new Vector2(
                    (Mathf.PerlinNoise(seedT, 1.3f) - 0.5f) * 2f * shakeMag,
                    (Mathf.PerlinNoise(4.7f, seedT) - 0.5f) * 2f * shakeMag)
                : Vector2.zero;

            Vector3 desired = new Vector3(
                targetPos.x + offset.x + _recoilOffset.x + shakeOffset.x,
                targetPos.y + offset.y + _recoilOffset.y + shakeOffset.y,
                -10f);
            transform.position = Vector3.Lerp(transform.position, desired, udt * SmoothSpeed);

            // Tactical zoom with +/-, PageUp/PageDown, or LeftCtrl + Mouse Wheel
            if (Input.GetKey(KeyCode.Equals) || Input.GetKey(KeyCode.KeypadPlus) || Input.GetKey(KeyCode.PageUp))
                _targetOrthoSize = Mathf.Max(5.0f, _targetOrthoSize - udt * 4.5f);
            if (Input.GetKey(KeyCode.Minus) || Input.GetKey(KeyCode.KeypadMinus) || Input.GetKey(KeyCode.PageDown))
                _targetOrthoSize = Mathf.Min(11.5f, _targetOrthoSize + udt * 4.5f);
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            {
                float wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) > 0.05f)
                    _targetOrthoSize = Mathf.Clamp(_targetOrthoSize - wheel * 0.65f, 5.0f, 11.5f);
            }

            _cam.orthographicSize = Mathf.Lerp(_cam.orthographicSize, _targetOrthoSize, udt * 9f);
        }

        public void SnapImmediately()
        {
            if (Target != null)
                transform.position = new Vector3(Target.position.x, Target.position.y, -10f);
            _trauma = 0f;
            _recoilOffset = Vector2.zero;
        }
    }
}
