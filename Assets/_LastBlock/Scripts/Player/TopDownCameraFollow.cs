using UnityEngine;

namespace LastBlock.Player
{
    /// <summary>
    /// Smooth top-down pixel-art tactical camera with subtle cursor look-ahead and zoom control.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class TopDownCameraFollow : MonoBehaviour
    {
        public Transform Target;
        public float SmoothSpeed = 8.5f;
        public float CursorLookAheadWeight = 0.14f;
        public float MaxLookAheadOffset = 2.2f;
        public float DefaultOrthoSize = 7.5f;

        private Camera _cam;

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            _cam.orthographic = true;
            _cam.orthographicSize = DefaultOrthoSize;
            _cam.backgroundColor = new Color(0.03f, 0.035f, 0.04f, 1f);
            _cam.transparencySortMode = TransparencySortMode.CustomAxis;
            _cam.transparencySortAxis = new Vector3(0f, 1f, 0f);
        }

        private void LateUpdate()
        {
            if (Target == null) return;

            Vector2 targetPos = Target.position;
            Vector3 mouseScreen = Input.mousePosition;
            mouseScreen.z = -transform.position.z;
            Vector2 mouseWorld = _cam.ScreenToWorldPoint(mouseScreen);

            Vector2 offset = (mouseWorld - targetPos) * CursorLookAheadWeight;
            if (offset.magnitude > MaxLookAheadOffset)
                offset = offset.normalized * MaxLookAheadOffset;

            Vector3 desired = new Vector3(targetPos.x + offset.x, targetPos.y + offset.y, -10f);
            transform.position = Vector3.Lerp(transform.position, desired, Time.unscaledDeltaTime * SmoothSpeed);

            // Optional tactical zoom with +/- or PageUp/PageDown
            if (Input.GetKey(KeyCode.Equals) || Input.GetKey(KeyCode.KeypadPlus))
                _cam.orthographicSize = Mathf.Max(5.0f, _cam.orthographicSize - Time.unscaledDeltaTime * 4f);
            if (Input.GetKey(KeyCode.Minus) || Input.GetKey(KeyCode.KeypadMinus))
                _cam.orthographicSize = Mathf.Min(11.5f, _cam.orthographicSize + Time.unscaledDeltaTime * 4f);
        }

        public void SnapImmediately()
        {
            if (Target != null)
                transform.position = new Vector3(Target.position.x, Target.position.y, -10f);
        }
    }
}
