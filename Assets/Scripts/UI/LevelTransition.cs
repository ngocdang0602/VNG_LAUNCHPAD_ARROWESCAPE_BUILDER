using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace ArrowEscape.UI
{
    /// <summary>
    /// The loading sweep between levels: a row of drones carrying arrows flies up the screen,
    /// trailing smoke. Above the smoke you still see the old level (a frozen picture of it),
    /// below it the new level is already there.
    ///
    ///   1. Freeze: the camera renders the current level into a texture, shown full screen.
    ///   2. Load: the new level is built underneath (timed with a stopwatch).
    ///   3. Sweep: drones + fog move from the bottom of the screen to the top. The sweep lasts as
    ///      long as the loading took, but never less than Min Duration, so it can be seen.
    ///
    /// Everything is drawn on its own Screen Space Overlay canvas that sits under the HUD.
    /// Without a Drone Sprite it draws simple placeholder drones; drop in your own top-down
    /// drone art (pointing up, transparent background) to replace them.
    /// </summary>
    [DisallowMultipleComponent]
    public class LevelTransition : MonoBehaviour
    {
        [Header("Timing")]
        [Tooltip("Shortest the sweep can take, in seconds. Loading that takes longer stretches the sweep to match.")]
        [SerializeField, Min(0.1f)] private float minDuration = 1.2f;
        [Tooltip("Also play it when the game starts, sweeping up from a plain color.")]
        [SerializeField] private bool playOnFirstLoad = true;
        [SerializeField] private Color firstLoadColor = new Color(0.08f, 0.09f, 0.12f);
        [Tooltip("Draw order among overlay canvases. Below the HUD (0) keeps the HUD on top.")]
        [SerializeField] private int sortingOrder = -10;
        [Tooltip("Draw order of the drones + their smoke: above the HUD (0), tutorial (4) and combo (5).")]
        [SerializeField] private int droneSortingOrder = 10;
        [Tooltip("Menus are lifted to this order so they stay ABOVE the drones (pause, end panel, back confirm). " +
                 "Keep it below the confetti (20) so confetti still falls over the end panel.")]
        [SerializeField] private int menuSortingOrder = 15;
        [Tooltip("Extra panels to keep above the drones (the pause, end and back-confirm panels are found automatically).")]
        [SerializeField] private GameObject[] extraMenus;

        [Header("Drones")]
        [Tooltip("Optional top-down drone art, pointing up. Empty = built-in placeholder drones.")]
        [SerializeField] private Sprite droneSprite;
        [Tooltip("One image per position, from the MIDDLE outward:\n" +
                 "  Element 0 = middle drone\n  Element 1 = the two drones next to it\n  Element 2 = the next two out, etc.\n" +
                 "Fewer images than positions = the last one repeats. Empty (or an empty slot) = Drone Sprite above.")]
        [SerializeField] private Sprite[] droneSprites;
        [Tooltip("Flip the left-side drones horizontally, so a pair mirrors each other.")]
        [SerializeField] private bool mirrorLeftSide = false;
        [SerializeField] private bool arrowOnDrone = true;
        [SerializeField, Range(1, 9)] private int droneCount = 5;
        [Tooltip("Drone size as a share of the screen width.")]
        [SerializeField, Range(0.04f, 0.3f)] private float droneSize = 0.12f;
        [Tooltip("How far the side drones trail behind the middle one, in drone sizes. Makes an arrow-head (V) shape.")]
        [SerializeField, Range(0f, 1.5f)] private float formationDepth = 0.45f;
        [SerializeField] private Color droneBodyColor = new Color(0.17f, 0.18f, 0.22f);

        [Header("Fog")]
        [Tooltip("Optional smoke images (transparent background). Each puff picks one at random and spins it, " +
                 "so 2-4 different puffs look like rolling smoke. Empty = built-in soft blob.")]
        [SerializeField] private Texture[] puffTextures = new Texture[0];
        [Tooltip("Optional image for the fog band, stretched across the screen. It should be thick in the middle " +
                 "and fade out at the top and bottom edges. Empty = built-in gradient.")]
        [SerializeField] private Texture fogTexture;
        [Tooltip("Multiplies the images above. White keeps their own colors.")]
        [SerializeField] private Color fogColor = new Color(0.86f, 0.87f, 0.9f, 1f);
        [Tooltip("Height of the fog band as a share of the screen height.")]
        [SerializeField, Range(0.1f, 0.8f)] private float fogHeight = 0.32f;
        [Tooltip("Smoke puffs each drone gives off per second.")]
        [SerializeField, Range(0f, 120f)] private float puffsPerSecond = 45f;
        [SerializeField, Range(0.2f, 3f)] private float puffLifetime = 0.9f;
        [Tooltip("Scales every smoke puff. 1 = default (puffs start about drone-sized and grow to ~3x). 2 = twice as big.")]
        [SerializeField, Range(0.2f, 5f)] private float puffSize = 1f;

        /// <summary>True while the sweep runs. Input and the level clock wait for it.</summary>
        public static bool IsPlaying { get; private set; }

        private sealed class Drone
        {
            public RectTransform Rect;
            public float X, Lag, Phase;
            public readonly List<RectTransform> Blades = new List<RectTransform>();
        }

        private sealed class Puff
        {
            public RectTransform Rect;
            public RawImage Image;
            public float Age, Life, Size0, Size1, Aspect = 1f;
            public Vector2 Velocity;
        }

        private GameObject _root;
        private RectTransform _oldMask;
        private RawImage _oldImage;
        private RectTransform _fog;
        private RectTransform _puffLayer, _droneLayer;
        private readonly List<Drone> _drones = new List<Drone>();
        private readonly List<Puff> _puffs = new List<Puff>();
        private readonly List<float> _emitCarry = new List<float>();
        private RenderTexture _frame;
        private Coroutine _routine;
        private float _builtForWidth = -1f;

        private static Texture2D _softTex, _discTex, _triangleTex, _fogTex;

        // ================================================================== public

        /// <summary>
        /// Runs <paramref name="load"/> under the sweep. <paramref name="firstLoad"/>: nothing is on screen yet,
        /// so the sweep starts from First Load Color (or is skipped if Play On First Load is off).
        /// </summary>
        public void Play(Action load, bool firstLoad)
        {
            if (load == null) return;
            if (IsPlaying) return; // one at a time; the caller's load is dropped like a double tap
            if (firstLoad && !playOnFirstLoad) { load(); return; }

            if (_routine != null) StopCoroutine(_routine); // a previous smoke tail still fading
            _routine = StartCoroutine(Run(load, firstLoad));
        }

        // ================================================================== the sweep

        private IEnumerator Run(Action load, bool firstLoad)
        {
            IsPlaying = true;
            Build();
            ClearPuffs();

            // Read the look each time, so Inspector changes show up on the next load without restarting Play.
            var fogImage = _fog.GetComponent<RawImage>();
            fogImage.texture = fogTexture != null ? fogTexture : FogTex();
            fogImage.color = fogColor;

            // 1. Freeze the old level (before anything changes this frame).
            bool captured = !firstLoad && CaptureFrame();
            _oldImage.texture = captured ? _frame : null;
            _oldImage.color = captured ? Color.white : firstLoadColor;
            _root.SetActive(true);
            Layout(0f, 0f);

            // 2. Build the new level underneath, and time it.
            var watch = Stopwatch.StartNew();
            try { load(); }
            catch (Exception e) { Debug.LogException(e); }
            float duration = Mathf.Max(minDuration, (float)watch.Elapsed.TotalSeconds);

            // 3. Sweep. Unscaled time, so it finishes even if the game is paused meanwhile.
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                Layout(t / duration, Time.unscaledDeltaTime);
                yield return null;
            }
            Layout(1f, 0f);
            IsPlaying = false; // the level is playable now; the last smoke fades over it

            while (_puffs.Exists(p => p.Rect.gameObject.activeSelf))
            {
                UpdatePuffs(Time.unscaledDeltaTime);
                yield return null;
            }
            _root.SetActive(false);
            _routine = null;
        }

        /// <summary>Places everything for sweep progress p (0 = old level covers the screen, 1 = all gone).</summary>
        private void Layout(float p, float dt)
        {
            // The canvas has no scaler, so 1 unit = 1 pixel. (Its own rect isn't sized yet on the very first frame.)
            float w = Screen.width, h = Screen.height;
            float fogH = fogHeight * h;
            float droneH = droneSize * w;

            // The "front" is where the drones fly. Fog trails below it; the old picture ends just inside the fog.
            float eased = p * p * (3f - 2f * p);
            float startFront = -fogH * 0.2f - droneH;
            float endFront = h + fogH * 1.05f + droneH * (1f + formationDepth);
            float front = Mathf.Lerp(startFront, endFront, eased);

            float oldBottom = Mathf.Clamp(front - fogH * 0.25f, 0f, h);
            _oldMask.sizeDelta = new Vector2(0f, h - oldBottom);
            _oldImage.rectTransform.sizeDelta = new Vector2(0f, h);

            _fog.anchoredPosition = new Vector2(0f, front - fogH);
            _fog.sizeDelta = new Vector2(w * 0.1f, fogH * 1.15f); // a little wider than the screen

            for (int i = 0; i < _drones.Count; i++)
            {
                var d = _drones[i];
                d.Phase += dt;
                float wobbleX = Mathf.Sin(d.Phase * 3.1f + i) * droneH * 0.06f;
                float wobbleY = Mathf.Sin(d.Phase * 4.3f + i * 1.7f) * droneH * 0.05f;
                float y = front - d.Lag * droneH + wobbleY;
                d.Rect.anchoredPosition = new Vector2(d.X * w + wobbleX, y);
                d.Rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(d.Phase * 2.3f + i) * 4f);
                foreach (var blade in d.Blades) blade.localRotation *= Quaternion.Euler(0f, 0f, 1400f * dt);

                // Smoke from under each drone.
                if (dt > 0f && puffsPerSecond > 0f)
                {
                    _emitCarry[i] += puffsPerSecond * dt;
                    while (_emitCarry[i] >= 1f)
                    {
                        _emitCarry[i] -= 1f;
                        SpawnPuff(new Vector2(d.X * w + UnityEngine.Random.Range(-0.3f, 0.3f) * droneH,
                                              y - droneH * UnityEngine.Random.Range(0.3f, 0.6f)), droneH, h);
                    }
                }
            }
            UpdatePuffs(dt);
        }

        // ================================================================== smoke

        private void SpawnPuff(Vector2 at, float droneH, float screenH)
        {
            var puff = _puffs.Find(p => !p.Rect.gameObject.activeSelf);
            if (puff == null)
            {
                var img = NewRaw("Puff", _puffLayer, SoftTex());
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = Vector2.zero;
                puff = new Puff { Rect = img.rectTransform, Image = img };
                _puffs.Add(puff);
            }

            var tex = PickPuffTexture();
            puff.Image.texture = tex;
            puff.Aspect = tex != null && tex.width > 0 ? tex.height / (float)tex.width : 1f;

            float s = screenH / 1000f;
            puff.Rect.gameObject.SetActive(true);
            puff.Rect.anchoredPosition = at;
            puff.Age = 0f;
            puff.Life = puffLifetime * UnityEngine.Random.Range(0.75f, 1.25f);
            puff.Size0 = droneH * puffSize * UnityEngine.Random.Range(0.6f, 0.9f);
            puff.Size1 = droneH * puffSize * UnityEngine.Random.Range(2.2f, 3.2f);
            puff.Velocity = new Vector2(UnityEngine.Random.Range(-60f, 60f), UnityEngine.Random.Range(-90f, -30f)) * s;
            puff.Rect.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
        }

        /// <summary>A random one of the assigned smoke images (skipping empty slots), or the built-in blob.</summary>
        private Texture PickPuffTexture()
        {
            int count = 0;
            if (puffTextures != null)
                foreach (var t in puffTextures) if (t != null) count++;
            if (count == 0) return SoftTex();

            int pick = UnityEngine.Random.Range(0, count);
            foreach (var t in puffTextures)
            {
                if (t == null) continue;
                if (pick-- == 0) return t;
            }
            return SoftTex();
        }

        private void UpdatePuffs(float dt)
        {
            foreach (var p in _puffs)
            {
                if (!p.Rect.gameObject.activeSelf) continue;
                p.Age += dt;
                float k = p.Age / p.Life;
                if (k >= 1f) { p.Rect.gameObject.SetActive(false); continue; }

                p.Rect.anchoredPosition += p.Velocity * dt;
                float size = Mathf.Lerp(p.Size0, p.Size1, 1f - (1f - k) * (1f - k));
                p.Rect.sizeDelta = new Vector2(size, size * p.Aspect); // keep the image's shape
                var c = fogColor;
                c.a *= 0.8f * Mathf.Pow(1f - k, 1.5f);
                p.Image.color = c;
            }
        }

        private void ClearPuffs()
        {
            foreach (var p in _puffs) p.Rect.gameObject.SetActive(false);
            for (int i = 0; i < _emitCarry.Count; i++) _emitCarry[i] = 0f;
        }

        // ================================================================== capture

        /// <summary>Renders the main camera into a texture right now. False if there's nothing to render with.</summary>
        private bool CaptureFrame()
        {
            var cam = Camera.main;
            if (cam == null) return false;

            int w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
            if (_frame == null || _frame.width != w || _frame.height != h)
            {
                if (_frame != null) { _frame.Release(); Destroy(_frame); }
                _frame = new RenderTexture(w, h, 24) { name = "OldLevelFrame" };
            }

            var request = new RenderPipeline.StandardRequest { destination = _frame };
            if (RenderPipeline.SupportsRenderRequest(cam, request))
            {
                RenderPipeline.SubmitRenderRequest(cam, request);
            }
            else
            {
                var previous = cam.targetTexture;
                cam.targetTexture = _frame;
                cam.Render();
                cam.targetTexture = previous;
            }
            return true;
        }

        /// <summary>Gives each menu panel its own canvas drawn above the drones (with a raycaster so buttons work).</summary>
        private void LiftMenus()
        {
            var menus = new List<GameObject>();
            foreach (var p in FindObjectsByType<PauseMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None)) menus.Add(p.Panel);
            foreach (var h in FindObjectsByType<GameHud>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { menus.Add(h.EndPanel); menus.Add(h.LosePanel); }
            foreach (var b in FindObjectsByType<BackToMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None)) menus.Add(b.ConfirmPanel);
            if (extraMenus != null) menus.AddRange(extraMenus);

            foreach (var m in menus)
            {
                if (m == null || m.GetComponentInParent<Canvas>(true) == null) continue;
                if (!m.TryGetComponent<Canvas>(out var c)) c = m.AddComponent<Canvas>();
                c.overrideSorting = true;
                c.sortingOrder = menuSortingOrder;
                if (!m.TryGetComponent<GraphicRaycaster>(out _)) m.AddComponent<GraphicRaycaster>();
            }
        }

        // ================================================================== building the overlay

        private void Build()
        {
            if (_root == null)
            {
                _root = new GameObject("LevelTransition", typeof(RectTransform), typeof(Canvas));
                _root.transform.SetParent(transform, false);
                var canvas = _root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = sortingOrder;

                // Old level picture, cut off at the bottom by a mask that shrinks as the fog rises.
                _oldMask = NewRect("OldLevel", _root.transform);
                _oldMask.anchorMin = new Vector2(0f, 1f);
                _oldMask.anchorMax = new Vector2(1f, 1f);
                _oldMask.pivot = new Vector2(0.5f, 1f);
                _oldMask.gameObject.AddComponent<RectMask2D>();
                _oldImage = NewRaw("Picture", _oldMask, null);
                var pic = _oldImage.rectTransform;
                pic.anchorMin = new Vector2(0f, 1f);
                pic.anchorMax = new Vector2(1f, 1f);
                pic.pivot = new Vector2(0.5f, 1f);

                var fogImage = NewRaw("Fog", _root.transform, FogTex());
                fogImage.color = fogColor;
                _fog = fogImage.rectTransform;
                _fog.anchorMin = new Vector2(0f, 0f);
                _fog.anchorMax = new Vector2(1f, 0f);
                _fog.pivot = new Vector2(0.5f, 0f);

                // Smoke + drones get their own sorting so they fly OVER the HUD; menus are lifted above them.
                var flyer = NewRect("Flyers", _root.transform);
                Stretch(flyer);
                var flyerCanvas = flyer.gameObject.AddComponent<Canvas>();
                flyerCanvas.overrideSorting = true;
                flyerCanvas.sortingOrder = droneSortingOrder;
                _puffLayer = NewRect("Smoke", flyer);
                Stretch(_puffLayer);
                _droneLayer = NewRect("Drones", flyer);
                Stretch(_droneLayer);
                LiftMenus();
            }

            // Drones are sized in pixels; rebuild them if the screen width changed (rotation, window resize).
            float w = Screen.width;
            if (_drones.Count != droneCount || !Mathf.Approximately(w, _builtForWidth)) BuildDrones(w);
        }

        private void BuildDrones(float screenW)
        {
            foreach (var d in _drones) Destroy(d.Rect.gameObject);
            _drones.Clear();
            _emitCarry.Clear();
            _builtForWidth = screenW;

            float size = droneSize * screenW;
            float center = (droneCount - 1) * 0.5f;
            for (int i = 0; i < droneCount; i++)
            {
                var drone = new Drone
                {
                    X = (i + 1f) / (droneCount + 1f),
                    Lag = center > 0f ? Mathf.Abs(i - center) / center * formationDepth : 0f,
                    Phase = UnityEngine.Random.Range(0f, 10f)
                };
                // Ring = how far from the middle: 0 = middle, 1 = its neighbours, 2 = next out...
                int ring = Mathf.FloorToInt(Mathf.Abs(i - center) + 0.5f);
                bool flip = mirrorLeftSide && i < center;
                drone.Rect = MakeDrone(_droneLayer, size, ArrowColor(i), drone.Blades, SpriteForRing(ring), flip);
                _drones.Add(drone);
                _emitCarry.Add(0f);
            }
        }

        /// <summary>Image for a ring (0 = middle). Last listed one repeats; empty = the single Drone Sprite.</summary>
        private Sprite SpriteForRing(int ring)
        {
            if (droneSprites != null && droneSprites.Length > 0)
            {
                var s = droneSprites[Mathf.Min(ring, droneSprites.Length - 1)];
                if (s != null) return s;
            }
            return droneSprite;
        }

        private RectTransform MakeDrone(Transform parent, float size, Color arrowColor, List<RectTransform> blades,
                                        Sprite sprite, bool flip)
        {
            var root = NewRect("Drone", parent);
            root.anchorMin = root.anchorMax = Vector2.zero;
            root.sizeDelta = new Vector2(size, size);

            if (sprite != null)
            {
                var art = new GameObject("Art", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                art.transform.SetParent(root, false);
                art.sprite = sprite;
                art.preserveAspect = true;
                art.raycastTarget = false;
                Stretch(art.rectTransform);
                if (flip) art.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            }
            else
            {
                // Placeholder quadcopter: X frame, 4 rotors with spinning blades, round body.
                var rotorShade = new Color(0.05f, 0.05f, 0.07f, 0.35f);
                foreach (float angle in new[] { 45f, -45f })
                {
                    var arm = NewRaw("Arm", root, null);
                    arm.color = droneBodyColor;
                    arm.rectTransform.sizeDelta = new Vector2(size * 1.0f, size * 0.09f);
                    arm.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
                }
                for (int k = 0; k < 4; k++)
                {
                    var at = new Vector2(k % 2 == 0 ? -1f : 1f, k < 2 ? -1f : 1f) * (size * 0.36f);
                    var rotor = NewRaw("Rotor", root, DiscTex());
                    rotor.color = rotorShade;
                    rotor.rectTransform.anchoredPosition = at;
                    rotor.rectTransform.sizeDelta = new Vector2(size * 0.44f, size * 0.44f);

                    var blade = NewRaw("Blade", root, null);
                    blade.color = droneBodyColor;
                    blade.rectTransform.anchoredPosition = at;
                    blade.rectTransform.sizeDelta = new Vector2(size * 0.42f, size * 0.05f);
                    blade.rectTransform.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 180f));
                    blades.Add(blade.rectTransform);
                }
                var body = NewRaw("Body", root, DiscTex());
                body.color = droneBodyColor;
                body.rectTransform.sizeDelta = new Vector2(size * 0.42f, size * 0.42f);
            }

            if (arrowOnDrone)
            {
                var arrow = NewRaw("Arrow", root, TriangleTex());
                arrow.color = arrowColor;
                arrow.rectTransform.sizeDelta = new Vector2(size * 0.34f, size * 0.34f);
                arrow.rectTransform.anchoredPosition = new Vector2(0f, size * 0.02f);
            }
            return root;
        }

        /// <summary>Same golden-ratio hues the arrows on the board use.</summary>
        private static Color ArrowColor(int i) => Color.HSVToRGB((i * 0.618034f) % 1f, 0.6f, 0.95f);

        // ================================================================== small helpers

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        private static RawImage NewRaw(string name, Transform parent, Texture texture)
        {
            var img = new GameObject(name, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            img.transform.SetParent(parent, false);
            img.texture = texture; // null draws plain white, tinted by color
            img.raycastTarget = false;
            return img;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        // Textures are drawn in code, so the effect needs no art files to work.

        private static Texture2D SoftTex() => _softTex != null ? _softTex : _softTex = MakeTex(64, 64, (x, y) =>
        {
            float r = Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) * 2f;
            return 1f - Mathf.SmoothStep(0.15f, 1f, r);
        });

        private static Texture2D DiscTex() => _discTex != null ? _discTex : _discTex = MakeTex(64, 64, (x, y) =>
        {
            float r = Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) * 2f;
            return Mathf.Clamp01((1f - r) * 32f);
        });

        /// <summary>An arrow head pointing up.</summary>
        private static Texture2D TriangleTex() => _triangleTex != null ? _triangleTex : _triangleTex = MakeTex(64, 64, (x, y) =>
        {
            const float tipY = 0.95f, baseY = 0.12f, halfBase = 0.42f;
            if (y < baseY || y > tipY) return 0f;
            float half = halfBase * (tipY - y) / (tipY - baseY);
            return Mathf.Abs(x - 0.5f) <= half ? 1f : 0f;
        }, supersample: 4);

        /// <summary>Fog band, bottom to top: fades in, thick in the middle, thinner at the top edge.</summary>
        private static Texture2D FogTex() => _fogTex != null ? _fogTex : _fogTex = MakeTex(4, 128, (x, y) =>
        {
            float rise = Mathf.SmoothStep(0f, 1f, y / 0.55f);
            float fall = 1f - Mathf.SmoothStep(0.85f, 1f, y);
            return rise * fall;
        });

        private static Texture2D MakeTex(int w, int h, Func<float, float, float> alpha, int supersample = 1)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "LevelTransitionTex"
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float sum = 0f;
                for (int sy = 0; sy < supersample; sy++)
                for (int sx = 0; sx < supersample; sx++)
                    sum += alpha((x + (sx + 0.5f) / supersample) / w, (y + (sy + 0.5f) / supersample) / h);
                float a = Mathf.Clamp01(sum / (supersample * supersample));
                px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        // ================================================================== cleanup

        private void OnDisable()
        {
            if (_routine != null) { StopCoroutine(_routine); _routine = null; }
            IsPlaying = false;
            if (_root != null) _root.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_frame != null) { _frame.Release(); Destroy(_frame); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => IsPlaying = false;
    }
}
