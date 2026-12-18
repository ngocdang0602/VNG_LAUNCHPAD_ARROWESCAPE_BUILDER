using UnityEngine;

namespace ArrowEscape.UI
{
    /// <summary>
    /// A confetti cannon you place by hand. Put it on any object (a UI object in your HUD canvas, or an empty
    /// in the scene), move it where the confetti should come from and ROTATE it to aim: it fires along its
    /// green (up, Y) axis. ConfettiBurst fires every active cannon in the scene.
    /// The Scene view shows its aim (yellow arrow) and spread (orange lines) when selected.
    /// Turn the component or object off to stop that cannon firing.
    /// </summary>
    public class ConfettiCannon : MonoBehaviour
    {
        [Tooltip("Random scatter around the aim, ± degrees. 180 = all directions.")]
        [Range(0f, 180f)] public float spread = 13f;
        [Min(1)] public int pieces = 55;
        [Tooltip("Launch speed range in UI pixels per second (reference 1080x1920).")]
        public Vector2 speed = new Vector2(1900f, 2900f);

        /// <summary>Where it is and where it points, on screen (pixels). False if it's behind the camera.</summary>
        public bool TryGetScreenAim(out Vector2 screenPos, out float angleFromUp)
        {
            screenPos = default;
            angleFromUp = 0f;

            Vector3 p0, p1;
            var canvas = GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                // UI object: its canvas's camera (null for Overlay, where world space already is screen pixels).
                var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                p0 = RectTransformUtility.WorldToScreenPoint(cam, transform.position);
                p1 = RectTransformUtility.WorldToScreenPoint(cam, transform.position + transform.up);
            }
            else
            {
                var cam = Camera.main;
                if (cam == null) return false;
                p0 = cam.WorldToScreenPoint(transform.position);
                p1 = cam.WorldToScreenPoint(transform.position + transform.up);
                if (p0.z < 0f) return false;
            }

            screenPos = p0;
            var dir = (Vector2)(p1 - p0);
            angleFromUp = dir.sqrMagnitude > 1e-6f ? Vector2.SignedAngle(Vector2.up, dir) : 0f;
            return true;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected() => DrawAim(1f);
        private void OnDrawGizmos() => DrawAim(0.35f);

        private void DrawAim(float alpha)
        {
            Vector3 pos = transform.position;
            float len = UnityEditor.HandleUtility.GetHandleSize(pos) * 1.5f; // same size on screen at any zoom
            Vector3 up = transform.up, forward = transform.forward;

            Gizmos.color = new Color(1f, 0.85f, 0.2f, alpha);
            Gizmos.DrawLine(pos, pos + up * len);
            Gizmos.DrawLine(pos + up * len, pos + Quaternion.AngleAxis(150f, forward) * up * (len * 0.25f) + up * len);
            Gizmos.DrawLine(pos + up * len, pos + Quaternion.AngleAxis(-150f, forward) * up * (len * 0.25f) + up * len);

            Gizmos.color = new Color(1f, 0.5f, 0.1f, alpha * 0.8f);
            Gizmos.DrawLine(pos, pos + Quaternion.AngleAxis(spread, forward) * up * (len * 0.8f));
            Gizmos.DrawLine(pos, pos + Quaternion.AngleAxis(-spread, forward) * up * (len * 0.8f));
        }
#endif
    }
}
