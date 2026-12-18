using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ArrowEscape.UI
{
    /// <summary>
    /// Makes a panel arrive instead of just appearing. Plays every time the panel is switched on (SetActive(true)):
    ///   1. this object (the dim background) fades in
    ///   2. the Box bounces in: 0.8 -> 1.05 -> 1
    ///   3. the Box's children pop in one after another (title, stats, buttons...)
    /// Works on any panel: just add it to the panel's root. GameHud adds one to the end panel automatically.
    /// Only scale and alpha are animated, so it never fights your layout. Runs on real time (works while paused).
    /// </summary>
    public class PanelPopIn : MonoBehaviour
    {
        [Tooltip("The part that bounces in. Empty = a child named 'Box', otherwise the first child.")]
        [SerializeField] private RectTransform box;

        [Header("Background fade")]
        [SerializeField] private bool fadeBackground = true;
        [SerializeField] private float fadeTime = 0.2f;

        [Header("Box bounce")]
        [SerializeField] private float boxStartScale = 0.8f;
        [Tooltip("How far past full size it goes before settling (1.05 = 5% overshoot).")]
        [SerializeField] private float boxOvershoot = 1.05f;
        [SerializeField] private float boxTime = 0.3f;

        [Header("Children one by one")]
        [SerializeField] private bool staggerChildren = true;
        [Tooltip("Wait after the box starts before the first child pops.")]
        [SerializeField] private float firstChildDelay = 0.15f;
        [Tooltip("Gap between two children.")]
        [SerializeField] private float childStep = 0.08f;
        [SerializeField] private float childTime = 0.2f;
        [SerializeField] private float childOvershoot = 1.12f;

        private CanvasGroup _group;
        private readonly Dictionary<Transform, Vector3> _homeScale = new Dictionary<Transform, Vector3>();
        private Coroutine _routine;

        private void Awake()
        {
            if (box == null)
            {
                box = transform.Find("Box") as RectTransform;
                if (box == null && transform.childCount > 0) box = transform.GetChild(0) as RectTransform;
            }
            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        }

        private void OnEnable()
        {
            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(Play());
        }

        private void OnDisable()
        {
            if (_routine != null) StopCoroutine(_routine);
            _routine = null;
            RestoreAll(); // if hidden mid-animation, next time starts from the real sizes
        }

        private IEnumerator Play()
        {
            // Hide everything at its start state on this very frame, so nothing flashes at full size.
            var children = new List<Transform>();
            if (box != null && staggerChildren)
                foreach (Transform c in box)
                    if (c.gameObject.activeSelf) children.Add(c);

            if (fadeBackground) _group.alpha = 0f;
            _group.interactable = false; // no accidental button taps while it's flying in
            if (box != null) box.localScale = Home(box) * boxStartScale;
            // Remember each child's real scale BEFORE hiding it (Home() reads the current scale the first time;
            // reading it after zeroing made every child pop back at scale 1 instead of the size you set).
            foreach (var c in children) { Home(c); c.localScale = Vector3.zero; }

            float t = 0f;
            float total = Mathf.Max(fadeTime, boxTime, firstChildDelay + childStep * children.Count + childTime);
            while (t < total)
            {
                t += Time.unscaledDeltaTime;

                if (fadeBackground) _group.alpha = Mathf.Clamp01(t / Mathf.Max(0.01f, fadeTime));
                if (box != null) box.localScale = Home(box) * Bounce(t / Mathf.Max(0.01f, boxTime), boxStartScale, boxOvershoot);

                for (int i = 0; i < children.Count; i++)
                {
                    float k = (t - firstChildDelay - childStep * i) / Mathf.Max(0.01f, childTime);
                    children[i].localScale = Home(children[i]) * (k <= 0f ? 0f : Bounce(k, 0f, childOvershoot));
                }
                yield return null;
            }

            RestoreAll();
            _routine = null;
        }

        /// <summary>from -> peak (at 60%) -> 1, eased. k is 0..1 (clamped).</summary>
        private static float Bounce(float k, float from, float peak)
        {
            k = Mathf.Clamp01(k);
            if (k < 0.6f)
            {
                float a = k / 0.6f;
                return Mathf.Lerp(from, peak, 1f - (1f - a) * (1f - a)); // ease out
            }
            return Mathf.Lerp(peak, 1f, Mathf.SmoothStep(0f, 1f, (k - 0.6f) / 0.4f));
        }

        /// <summary>The size you gave it in the editor (remembered the first time it's animated).</summary>
        private Vector3 Home(Transform t)
        {
            if (!_homeScale.TryGetValue(t, out var s))
            {
                s = t.localScale == Vector3.zero ? Vector3.one : t.localScale;
                _homeScale[t] = s;
            }
            return s;
        }

        private void RestoreAll()
        {
            foreach (var pair in _homeScale)
                if (pair.Key != null) pair.Key.localScale = pair.Value;
            if (_group != null)
            {
                _group.alpha = 1f;
                _group.interactable = true;
            }
        }
    }
}
