using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace ArrowEscape.UI
{
    /// <summary>
    /// Confetti made of UI Images, fired from "cannons" (a list in the Inspector: add as many as you like).
    /// Pieces shoot out, slow down, fall with gravity, spin, flip like paper and fade out.
    ///
    /// Many at once:
    ///   - Play() can be called any number of times; each call ADDS a burst, earlier ones keep flying.
    ///   - Waves > 1 fires every cannon again a few times, for a longer celebration.
    ///   - PlayAt(screenPoint) / PlayAtViewport(0..1) pops a round burst anywhere (e.g. where the last arrow left).
    /// All bursts share one pool of pieces, so many bursts don't keep creating objects.
    ///
    /// Why UI and not a Particle System: the end panel is on a Screen Space - Overlay canvas, which is always
    /// drawn on top of the 3D world, so world particles would end up behind the panel. This has its own
    /// overlay canvas drawn above the HUD, never blocks taps, and needs no extra package.
    ///
    /// Setup: none (GameHud creates one if it can't find one). Add it to an object yourself to tune it.
    /// </summary>
    public class ConfettiBurst : MonoBehaviour
    {
        [Serializable]
        public class Cannon
        {
            [Tooltip("Where it fires from, as a share of the screen: (0,0) bottom-left, (1,1) top-right.")]
            public Vector2 position = new Vector2(0.03f, 0f);
            [Tooltip("Aim in degrees from straight up. Negative = toward the right, positive = toward the left.")]
            public float angle = -22f;
            [Tooltip("Random spread around the aim, ± degrees. 180 = all directions.")]
            public float spread = 13f;
            [Min(1)] public int pieces = 55;
            [Tooltip("Launch speed range in UI pixels per second.")]
            public Vector2 speed = new Vector2(1900f, 2900f);
        }

        [Header("Cannons")]
        [Tooltip("Fire from every active ConfettiCannon object in the scene (place + rotate them by hand).\n" +
                 "If there are none, the number-based Cannons list below is used instead.")]
        [SerializeField] private bool useSceneCannons = true;
        [Tooltip("Fallback when no ConfettiCannon objects exist (or Use Scene Cannons is off).")]
        [SerializeField] private Cannon[] cannons =
        {
            new Cannon { position = new Vector2(0.03f, 0f), angle = -22f },
            new Cannon { position = new Vector2(0.97f, 0f), angle = 22f },
        };
        [Tooltip("How many times every cannon fires per Play().")]
        [SerializeField, Min(1)] private int waves = 1;
        [Tooltip("Seconds between waves.")]
        [SerializeField] private float waveInterval = 0.35f;
        [Tooltip("A cannon's pieces leave over this many seconds instead of all at once.")]
        [SerializeField] private float spawnSpread = 0.15f;

        [Header("Look")]
        [Tooltip("Shapes to pick from at random. Empty = plain rectangles.")]
        [SerializeField] private Sprite[] sprites;
        [SerializeField] private Color[] colors =
        {
            new Color(1f, 0.36f, 0.36f), new Color(1f, 0.78f, 0.25f), new Color(0.45f, 0.9f, 0.5f),
            new Color(0.4f, 0.7f, 1f), new Color(0.8f, 0.5f, 1f), new Color(1f, 0.55f, 0.8f),
        };
        [Tooltip("Piece size in UI pixels (reference 1080x1920). Width and height are each randomised ±30%.")]
        [SerializeField] private Vector2 pieceSize = new Vector2(22f, 36f);

        [Header("Motion")]
        [SerializeField] private float gravity = 2400f;
        [Tooltip("Air drag (0 = none). Higher = slows down faster, floatier fall.")]
        [SerializeField] private float drag = 1.6f;
        [Tooltip("Max falling speed (paper doesn't fall fast).")]
        [SerializeField] private float maxFallSpeed = 650f;
        [SerializeField] private Vector2 spinRange = new Vector2(-540f, 540f);
        [Tooltip("Flips per second (the paper turning over).")]
        [SerializeField] private Vector2 flutterRange = new Vector2(2f, 5f);
        [SerializeField] private float lifetime = 2.8f;
        [SerializeField] private float fadeOutTime = 0.6f;
        [Tooltip("Safety cap on pieces alive at once (all bursts together). Past it, extra pieces are skipped " +
                 "(never taken from cannons that already fired) and a warning is logged.")]
        [SerializeField, Min(10)] private int maxPiecesAlive = 2000;
        [Tooltip("Log every cannon on each Play: fired, or why not (inactive, off screen...). Untick when it all works.")]
        [SerializeField] private bool logCannons = true;

        [Header("Canvas")]
        [Tooltip("Canvas to draw the confetti in (it fills the whole screen of that canvas, using its Canvas Scaler).\n" +
                 "Empty = the canvas this object sits in (e.g. your HUD), or a new full-screen canvas if it's in none.")]
        [SerializeField] private Canvas targetCanvas;
        [Tooltip("How far above that canvas the confetti is drawn. Positive = over its panels.")]
        [SerializeField] private int sortingOrder = 20;

        private class Piece
        {
            public RectTransform Rect;
            public Image Image;
            public Vector2 Velocity;
            public float Spin, Flutter, Phase, Age, Delay;
            public Color Color;
        }

        private RectTransform _area;
        private Camera _uiCamera; // null for Overlay canvases; the canvas camera for Screen Space - Camera
        private readonly List<Piece> _alive = new List<Piece>();  // flying (or waiting for their delay)
        private readonly Stack<Piece> _free = new Stack<Piece>(); // pool

        private void Awake() => EnsureCanvas();

        // ---------------------------------------------------------------- API

        /// <summary>Fire every cannon (Waves times). Adds to anything already flying.</summary>
        public void Play()
        {
            EnsureCanvas();
            StartCoroutine(FireWaves());
        }

        /// <summary>A round burst at a screen point (pixels, e.g. from Camera.WorldToScreenPoint or a tap).</summary>
        public void PlayAt(Vector2 screenPoint, int pieces = 40)
        {
            EnsureCanvas();
            StartCoroutine(FireNextFrame(() =>
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_area, screenPoint, _uiCamera, out var local);
                Fire(local, 0f, 180f, pieces, new Vector2(900f, 1600f));
            }));
        }

        /// <summary>A round burst at a screen position given as 0..1 (0.5, 0.5 = middle).</summary>
        public void PlayAtViewport(Vector2 viewport, int pieces = 40) =>
            PlayAt(new Vector2(viewport.x * Screen.width, viewport.y * Screen.height), pieces);

        /// <summary>Remove all confetti now (e.g. when the next level starts).</summary>
        public void Clear()
        {
            StopAllCoroutines();
            foreach (var p in _alive) Recycle(p);
            _alive.Clear();
        }

        // ---------------------------------------------------------------- firing

        private IEnumerator FireWaves()
        {
            // A canvas made this frame isn't sized to the screen yet; wait one frame so positions are right.
            yield return null;
            for (int wave = 0; wave < waves; wave++)
            {
                if (wave > 0) yield return new WaitForSecondsRealtime(waveInterval);

                // Placed cannons first: read where they are and where they point right now.
                if (useSceneCannons)
                {
                    // Include inactive ones only to report them: a cannon under a hidden panel doesn't fire.
                    var placed = FindObjectsByType<ConfettiCannon>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID);
                    bool firedAny = false;
                    var report = logCannons && wave == 0 ? new System.Text.StringBuilder() : null;
                    foreach (var c in placed)
                    {
                        if (!c.isActiveAndEnabled)
                        {
                            report?.AppendLine($"  '{c.name}': NOT fired, it (or a parent) is inactive/disabled.");
                            continue;
                        }
                        if (!c.TryGetScreenAim(out var screen, out float aim))
                        {
                            report?.AppendLine($"  '{c.name}': NOT fired, behind the camera / no camera.");
                            continue;
                        }
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(_area, screen, _uiCamera, out var local);
                        int launched = Fire(local, aim, c.spread, c.pieces, c.speed);
                        firedAny = true;

                        bool onScreen = screen.x >= 0f && screen.x <= Screen.width && screen.y >= 0f && screen.y <= Screen.height;
                        report?.AppendLine($"  '{c.name}': fired {launched}/{c.pieces} at screen {screen:F0}, aim {aim:F0}° from up" +
                                           (onScreen ? "" : "  <- OFF SCREEN, pieces may never be seen"));
                    }
                    if (report != null)
                        Debug.Log($"ConfettiBurst: {placed.Length} cannon(s) found (untick Log Cannons to hide this)\n{report}", this);
                    if (firedAny) continue;
                }

                if (cannons == null) yield break;
                var size = _area.rect.size;
                foreach (var c in cannons)
                {
                    // Viewport 0..1 -> position from the screen centre (the pieces' anchor).
                    var at = new Vector2((c.position.x - 0.5f) * size.x, (c.position.y - 0.5f) * size.y);
                    Fire(at, c.angle, c.spread, c.pieces, c.speed);
                }
            }
        }

        private IEnumerator FireNextFrame(Action fire)
        {
            yield return null;
            fire();
        }

        /// <summary>Returns how many pieces actually launched (fewer if the cap was hit).</summary>
        private int Fire(Vector2 at, float angle, float spread, int count, Vector2 speed)
        {
            for (int i = 0; i < count; i++)
            {
                var p = Take();
                if (p == null)
                {
                    Debug.LogWarning($"ConfettiBurst: {count - i} pieces skipped, {maxPiecesAlive} already flying. " +
                                     "Raise Max Pieces Alive, or lower Pieces / Waves.", this);
                    return i;
                }
                p.Rect.anchoredPosition = at;
                var dir = Quaternion.Euler(0f, 0f, angle + Random.Range(-spread, spread)) * Vector3.up;
                p.Velocity = (Vector2)dir * Random.Range(speed.x, speed.y);

                p.Rect.sizeDelta = new Vector2(pieceSize.x * Random.Range(0.7f, 1.3f), pieceSize.y * Random.Range(0.7f, 1.3f));
                p.Rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                p.Spin = Random.Range(spinRange.x, spinRange.y);
                p.Flutter = Random.Range(flutterRange.x, flutterRange.y);
                p.Phase = Random.Range(0f, Mathf.PI * 2f);
                p.Age = 0f;
                p.Delay = Random.Range(0f, spawnSpread);

                p.Color = colors != null && colors.Length > 0 ? colors[Random.Range(0, colors.Length)] : Color.white;
                p.Image.sprite = sprites != null && sprites.Length > 0 ? sprites[Random.Range(0, sprites.Length)] : null;
                p.Image.color = p.Color;
                p.Rect.gameObject.SetActive(false); // shown once its delay is over
                _alive.Add(p);
            }
            return count;
        }

        // ---------------------------------------------------------------- simulation (one loop for every burst)

        private void Update()
        {
            if (_alive.Count == 0) return;
            // Cap the step: one slow frame (e.g. the win frame, when the end panel appears) must not make pieces
            // jump. Without this, upward cannons lost all their speed in that frame and dropped off the bottom.
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
            float bottom = -_area.rect.height * 0.5f - 100f;

            for (int i = _alive.Count - 1; i >= 0; i--)
            {
                var p = _alive[i];
                if (p.Delay > 0f) { p.Delay -= dt; continue; }
                if (!p.Rect.gameObject.activeSelf)
                {
                    p.Rect.gameObject.SetActive(true);
                    continue; // first frame: just appear at the cannon, start moving next frame
                }
                p.Age += dt;

                p.Velocity.y -= gravity * dt;
                p.Velocity *= Mathf.Exp(-drag * dt); // smooth drag: slows down the same at any frame rate, never zeroes
                if (p.Velocity.y < -maxFallSpeed) p.Velocity.y = -maxFallSpeed;

                p.Rect.anchoredPosition += p.Velocity * dt;
                p.Rect.localRotation = Quaternion.Euler(0f, 0f, p.Rect.localEulerAngles.z + p.Spin * dt);
                // Flutter: squash the width with a cosine, so it looks like paper turning over.
                p.Rect.localScale = new Vector3(Mathf.Cos(p.Phase + p.Age * p.Flutter * Mathf.PI * 2f), 1f, 1f);

                float fade = Mathf.Clamp01((lifetime - p.Age) / Mathf.Max(0.01f, fadeOutTime));
                p.Image.color = new Color(p.Color.r, p.Color.g, p.Color.b, p.Color.a * fade);

                if (p.Age >= lifetime || p.Rect.anchoredPosition.y < bottom)
                {
                    Recycle(p);
                    _alive.RemoveAt(i);
                }
            }
        }

        // ---------------------------------------------------------------- pool

        private Piece Take()
        {
            if (_alive.Count >= maxPiecesAlive) return null; // over the cap: skip, don't steal from other cannons
            if (_free.Count > 0) return _free.Pop();

            var go = new GameObject("Confetti", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(_area, false);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            go.SetActive(false);
            return new Piece { Rect = rt, Image = image };
        }

        private void Recycle(Piece p)
        {
            p.Rect.gameObject.SetActive(false);
            _free.Push(p);
        }

        /// <summary>
        /// Where the pieces live: a full-screen layer.
        ///   - Target Canvas set, or this object is inside a canvas (e.g. your HUD): a layer stretched over that
        ///     canvas's ROOT, so it follows the same Canvas Scaler as the rest of your UI on every phone.
        ///   - Otherwise: its own full-screen overlay canvas.
        /// The layer has its own sorting (override sorting), so confetti is drawn over the panel either way.
        /// </summary>
        private void EnsureCanvas()
        {
            if (_area != null) return;

            var host = targetCanvas != null ? targetCanvas.rootCanvas : GetComponentInParent<Canvas>()?.rootCanvas;

            if (host != null)
            {
                var layerGo = new GameObject("ConfettiLayer", typeof(RectTransform), typeof(Canvas));
                var layer = (RectTransform)layerGo.transform;
                layer.SetParent(host.transform, false);
                layer.anchorMin = Vector2.zero;   // stretch over the whole canvas = the whole screen
                layer.anchorMax = Vector2.one;
                layer.offsetMin = layer.offsetMax = Vector2.zero;
                layer.SetAsLastSibling();

                var sub = layerGo.GetComponent<Canvas>();
                sub.overrideSorting = true;        // drawn above the panel regardless of sibling order
                sub.sortingOrder = host.sortingOrder + sortingOrder;
                // No GraphicRaycaster: confetti can never catch a tap.

                _area = layer;
                _uiCamera = host.renderMode == RenderMode.ScreenSpaceOverlay ? null : host.worldCamera;
                return;
            }

            // Not inside any canvas: make a root overlay canvas (root = not nested, so it fills the screen).
            var canvasGo = new GameObject("ConfettiCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // never narrower than 1080 on tall phones

            _area = (RectTransform)canvasGo.transform;
            _uiCamera = null;
        }
    }
}
