using System.Collections.Generic;
using ArrowEscape.Core;
using UnityEngine;

namespace ArrowEscape.View
{
    /// <summary>
    /// Draws a GridModel: a dark tile per cell, and an ArrowVisual per arrow.
    /// It only reacts to the model's events; it never changes the model.
    ///   ArrowAdded   -> spawn a visual
    ///   ArrowRemoved -> delete it at once
    ///   ArrowEscaped -> slide it off screen, then delete it
    ///   ArrowBlocked -> slide, bump the blocker, come back
    /// </summary>
    public class GridView : MonoBehaviour
    {
        public enum TileStyle
        {
            /// <summary>A dark square on every cell.</summary>
            Squares,
            /// <summary>A small round dot per cell (by default only where an arrow is).</summary>
            Dots
        }

        [Header("Layout")]
        [SerializeField] private float cellSize = 1f;
        [SerializeField, Range(0.1f, 1f)] private float bodyThickness = 0.45f;
        [SerializeField, Range(0.1f, 1f)] private float headSize = 0.75f;

        [Header("Tiles")]
        [SerializeField] private TileStyle tileStyle = TileStyle.Dots;
        [Tooltip("Dot diameter in cells. Dots are hidden while an arrow sits on them, so any size works.")]
        [SerializeField, Range(0.05f, 1f)] private float dotSize = 0.3f;
        [SerializeField] private Color dotColor = new Color(0.32f, 0.34f, 0.42f);
        [Tooltip("On: dots mark only the cells arrows sit on when the level starts; each shows once its arrow leaves and then stays. Off: every free cell has a dot.")]
        [SerializeField] private bool dotsOnlyUnderArrows = true;
        [Tooltip("How fast a dot grows in when its arrow leaves. Higher = snappier.")]
        [SerializeField] private float dotAnimSpeed = 14f;

        [Header("Colors")]
        [SerializeField] private Color tileColor = new Color(0.18f, 0.19f, 0.23f);
        [SerializeField] private Color noseColor = new Color(0.1f, 0.1f, 0.1f);

        [Header("Motion")]
        [SerializeField] private ArrowMotionSettings motion = new ArrowMotionSettings();

        [Header("Wrong arrow colour")]
        [Tooltip("An arrow tapped while blocked turns this colour, so the player knows not to tap it again. " +
                 "It goes back to its own colour as soon as it can move.")]
        [SerializeField] private bool markWrongArrows = true;
        [SerializeField] private Color wrongArrowColor = new Color(1f, 0.08f, 0.08f);

        [Header("Wrong move marker")]
        [Tooltip("Your X graphic (sprite or 3D). Empty = placeholder red X. Shown where a blocked arrow hits.")]
        [SerializeField] private GameObject wrongMarkerPrefab;
        [Tooltip("Size in cells.")]
        [SerializeField] private float wrongMarkerSize = 0.7f;
        [SerializeField] private Color wrongMarkerColor = new Color(0.95f, 0.15f, 0.2f);
        [Tooltip("Seconds it stays at full size before shrinking away.")]
        [SerializeField] private float wrongMarkerHold = 0.4f;

        [Header("Camera")]
        [SerializeField] private bool fitCameraToGrid = true;
        [Tooltip("The normal zoom (orthographic size). Every level uses this, so arrows stay the same size. " +
                 "1.4 = the Level 1 view. Bigger = zoomed out.")]
        [SerializeField] private float cameraBaseSize = 1.4f;
        [Tooltip("Only if the grid would not fit at the normal zoom, the camera zooms out just enough to fit, " +
                 "keeping this much space (world units) around the grid. 0.15 = one cell.")]
        [SerializeField] private float cameraEdgeMargin = 0.15f;
        [Tooltip("Part of the screen height covered by UI at the top and bottom (HUD, title). " +
                 "The grid is kept out of it when zooming out. 0.15 = 15% top and 15% bottom.")]
        [SerializeField, Range(0f, 0.4f)] private float cameraUiReserved = 0.15f;

        private GridModel _model;
        private Transform _tilesRoot;
        private Transform _arrowsRoot;
        private readonly Dictionary<int, ArrowVisual> _visuals = new Dictionary<int, ArrowVisual>();

        private Transform[,] _dots;      // null unless tileStyle is Dots
        private float[,] _dotScale;      // 0 = hidden, 1 = full size
        private bool[,] _hasDot;         // set once an arrow has covered the cell; never cleared, so the dots stay as the grid
        private bool _dotsAnimating;
        private Color? _singleArrowColor;
        private static Mesh _discMesh;

        public float CellSize => cellSize;

        /// <summary>Center of a cell in world space. Cell (0,0) sits at this object's position.</summary>
        public Vector3 GridToWorld(Vector2Int cell) => GridToWorld((Vector2)cell);

        public Vector3 GridToWorld(Vector2 cell) =>
            transform.position + new Vector3(cell.x * cellSize, cell.y * cellSize, 0f);

        /// <summary>Which cell a world point falls in (may be outside the grid; check with model.IsInside).</summary>
        public Vector2Int WorldToGrid(Vector3 world)
        {
            var local = (world - transform.position) / cellSize;
            return new Vector2Int(Mathf.RoundToInt(local.x), Mathf.RoundToInt(local.y));
        }

        /// <summary>
        /// Clears whatever was drawn and draws this model, then keeps in sync with it.
        /// <paramref name="arrowColor"/>: one color for every arrow, or null for a different color per arrow.
        /// </summary>
        public void Show(GridModel model, Color? arrowColor = null)
        {
            Unbind();
            ClearVisuals();
            _singleArrowColor = arrowColor;

            _model = model;
            _model.ArrowAdded += SpawnArrow;
            _model.ArrowRemoved += DespawnArrow;
            _model.ArrowEscaped += OnArrowEscaped;
            _model.ArrowBlocked += OnArrowBlocked;

            BuildTiles();
            foreach (var arrow in _model.Arrows) SpawnArrow(arrow);
            if (fitCameraToGrid) FitCamera();
        }

        private void OnDestroy() => Unbind();

        private void Update()
        {
            if (_dotsAnimating) AnimateDots(Time.deltaTime);
        }

        private void Unbind()
        {
            if (_model == null) return;
            _model.ArrowAdded -= SpawnArrow;
            _model.ArrowRemoved -= DespawnArrow;
            _model.ArrowEscaped -= OnArrowEscaped;
            _model.ArrowBlocked -= OnArrowBlocked;
            _model = null;
        }

        // ---------------------------------------------------------------- model events

        private void SpawnArrow(Arrow arrow)
        {
            var go = new GameObject($"Arrow_{arrow.Id}_{arrow.Direction}");
            go.transform.SetParent(_arrowsRoot, false);

            var visual = go.AddComponent<ArrowVisual>();
            visual.Init(arrow, cellSize, bodyThickness, headSize, _singleArrowColor ?? ColorForArrow(arrow.Id), noseColor, motion);
            _visuals[arrow.Id] = visual;

            if (_hasDot != null)
            {
                foreach (var c in arrow.Cells) _hasDot[c.x, c.y] = true;
                _dotsAnimating = true;
            }
        }

        private void DespawnArrow(Arrow arrow)
        {
            _dotsAnimating = true; // its cells are free: their dots appear
            if (!_visuals.TryGetValue(arrow.Id, out var visual)) return;
            _visuals.Remove(arrow.Id);
            if (visual != null) Destroy(visual.gameObject);
        }

        /// <summary>A red (wrong) arrow that can move now gets its own colour back. Also the one escaping.</summary>
        private void ClearFreedHighlights(int escapingId)
        {
            foreach (var pair in _visuals)
            {
                if (pair.Value == null || !pair.Value.TryGetComponent<ArrowHighlight>(out var h)) continue;
                bool free = pair.Key == escapingId ||
                            (_model.TryGetArrow(pair.Key, out var a) && _model.CheckMove(a).Outcome == MoveOutcome.Escaped);
                if (free) h.Clear();
            }
        }

        private void OnArrowEscaped(MoveResult result)
        {
            _dotsAnimating = true; // its cells are free: their dots grow in as it slides away
            ClearFreedHighlights(result.Arrow.Id);
            if (!_visuals.TryGetValue(result.Arrow.Id, out var visual)) return;
            _visuals.Remove(result.Arrow.Id); // the visual destroys itself when it's off screen

            // Slide until the tail has left the grid (body length + cells to the edge + 1), then off screen.
            float travel = (result.Arrow.Length - 1) + (result.FreeSteps + 1) + OffscreenMarginCells(result.Arrow.Direction);
            visual.PlayEscape(travel);
        }

        /// <summary>Fires when a blocked arrow actually HITS (after its slide), not when it is tapped.</summary>
        public static event System.Action<MoveResult> BumpImpact;

        private void OnArrowBlocked(MoveResult result)
        {
            if (!_visuals.TryGetValue(result.Arrow.Id, out var visual)) return;

            _visuals.TryGetValue(result.BlockerId, out var blocker);
            var dir = result.Arrow.Direction.ToOffset();
            bool hitSelf = result.BlockerId == result.Arrow.Id;

            visual.PlayBump(result.FreeSteps, () =>
            {
                if (!hitSelf && blocker != null) blocker.Punch(dir);
                SpawnWrongMarker(result);
                if (markWrongArrows && visual != null && _visuals.ContainsKey(result.Arrow.Id))
                    ArrowHighlight.Apply(visual.gameObject, wrongArrowColor);
                BumpImpact?.Invoke(result); // e.g. SoundManager plays the bump here, in sync with the hit
            });
        }

        /// <summary>The X, at the contact point: half a cell past the last free cell in front of the head.</summary>
        private void SpawnWrongMarker(MoveResult result)
        {
            if (_arrowsRoot == null) return; // under the arrows root, so a restart clears it
            Vector2 cell = result.Arrow.Head + (Vector2)result.Arrow.Direction.ToOffset() * (result.FreeSteps + 0.5f);
            // Negative Z = toward the camera, so it's drawn over the arrows.
            var local = new Vector3(cell.x * cellSize, cell.y * cellSize, -cellSize);
            WrongMarker.Spawn(_arrowsRoot, local, wrongMarkerPrefab, wrongMarkerSize * cellSize, wrongMarkerColor, wrongMarkerHold);
        }

        // ---------------------------------------------------------------- building

        private void ClearVisuals()
        {
            if (_tilesRoot != null) Destroy(_tilesRoot.gameObject);
            if (_arrowsRoot != null) Destroy(_arrowsRoot.gameObject); // also removes arrows still flying out
            _visuals.Clear();

            _tilesRoot = new GameObject("Tiles").transform;
            _tilesRoot.SetParent(transform, false);
            _arrowsRoot = new GameObject("Arrows").transform;
            _arrowsRoot.SetParent(transform, false);
        }

        private void BuildTiles()
        {
            _dots = null;
            _dotScale = null;
            _hasDot = null;
            _dotsAnimating = false;

            if (tileStyle == TileStyle.Squares)
            {
                for (int x = 0; x < _model.Width; x++)
                for (int y = 0; y < _model.Height; y++)
                {
                    var tile = BlockFactory.Create(PrimitiveType.Quad, $"Tile_{x}_{y}", _tilesRoot, tileColor);
                    tile.transform.localPosition = new Vector3(x * cellSize, y * cellSize, 0.5f); // behind the arrows
                    tile.transform.localScale = Vector3.one * (cellSize * 0.95f);
                }
                return;
            }

            // Dots: a flat disc per cell. Cells start at their final size so nothing pops in on load.
            _dots = new Transform[_model.Width, _model.Height];
            _dotScale = new float[_model.Width, _model.Height];
            _hasDot = new bool[_model.Width, _model.Height];
            for (int x = 0; x < _model.Width; x++)
            for (int y = 0; y < _model.Height; y++)
            {
                _hasDot[x, y] = !dotsOnlyUnderArrows || _model.GetArrowIdAt(new Vector2Int(x, y)) != GridModel.Empty;
                var dot = BlockFactory.Create(PrimitiveType.Quad, $"Dot_{x}_{y}", _tilesRoot, dotColor);
                dot.GetComponent<MeshFilter>().sharedMesh = DiscMesh();
                dot.transform.localPosition = new Vector3(x * cellSize, y * cellSize, 0.5f); // behind the arrows
                _dots[x, y] = dot.transform;
                _dotScale[x, y] = DotTarget(x, y);
                ApplyDot(x, y);
            }
        }

        /// <summary>
        /// Shown once the cell is part of the grid AND no arrow sits on it. Hiding it under arrows means
        /// it can never peek out at bends or edges, whatever the arrow's shape or thickness.
        /// </summary>
        private float DotTarget(int x, int y) =>
            _hasDot[x, y] && _model.GetArrowIdAt(new Vector2Int(x, y)) == GridModel.Empty ? 1f : 0f;

        /// <summary>Grows dots in when an arrow leaves their cell, hides them when one arrives. Stops once all have arrived.</summary>
        private void AnimateDots(float dt)
        {
            if (_dots == null || _model == null) { _dotsAnimating = false; return; }

            bool moving = false;
            float step = dotAnimSpeed * dt;
            for (int x = 0; x < _model.Width; x++)
            for (int y = 0; y < _model.Height; y++)
            {
                float target = DotTarget(x, y);
                float s = _dotScale[x, y];
                if (Mathf.Approximately(s, target)) continue;

                _dotScale[x, y] = Mathf.MoveTowards(s, target, step);
                ApplyDot(x, y);
                moving = true;
            }
            _dotsAnimating = moving;
        }

        private void ApplyDot(int x, int y)
        {
            float s = _dotScale[x, y];
            var dot = _dots[x, y];
            dot.gameObject.SetActive(s > 0.001f);
            float eased = 1f - (1f - s) * (1f - s); // ease-out: quick to appear, soft at the end
            dot.localScale = new Vector3(eased * dotSize * cellSize, eased * dotSize * cellSize, 1f);
        }

        /// <summary>A flat circle of diameter 1 facing the camera (-Z), like the built-in Quad.</summary>
        private static Mesh DiscMesh()
        {
            if (_discMesh != null) return _discMesh;

            const int segments = 40;
            var vertices = new Vector3[segments + 1];
            var normals = new Vector3[segments + 1];
            var uvs = new Vector2[segments + 1];
            var triangles = new int[segments * 3];

            vertices[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.5f;
                vertices[i + 1] = p;
                uvs[i + 1] = p + new Vector2(0.5f, 0.5f);

                // Clockwise as seen from the camera, so the front face points at it.
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = (i + 1) % segments + 1;
                triangles[i * 3 + 2] = i + 1;
            }
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.back;

            _discMesh = new Mesh { name = "Disc", vertices = vertices, normals = normals, uv = uvs, triangles = triangles };
            _discMesh.RecalculateBounds();
            return _discMesh;
        }

        /// <summary>Spreads hues with the golden ratio so neighbouring ids get clearly different colors.</summary>
        private static Color ColorForArrow(int id)
        {
            float hue = (id * 0.618034f) % 1f;
            return Color.HSVToRGB(hue, 0.6f, 0.95f);
        }

        // ---------------------------------------------------------------- camera

        /// <summary>Extra cells to travel after leaving the grid so the arrow is past the screen edge.</summary>
        private int OffscreenMarginCells(Direction direction)
        {
            var cam = Camera.main;
            if (cam == null || !cam.orthographic) return 10;

            bool horizontal = direction == Direction.Left || direction == Direction.Right;
            float halfVisible = horizontal ? cam.orthographicSize * cam.aspect : cam.orthographicSize;
            float halfGrid = (horizontal ? _model.Width : _model.Height) * cellSize * 0.5f;
            return Mathf.CeilToInt(Mathf.Max(0f, halfVisible - halfGrid) / cellSize) + 1;
        }

        private void FitCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;

            var center = GridToWorld(new Vector2((_model.Width - 1) * 0.5f, (_model.Height - 1) * 0.5f));
            cam.orthographic = true;
            cam.transform.SetPositionAndRotation(center + new Vector3(0f, 0f, -10f), Quaternion.identity);

            float halfHeight = _model.Height * cellSize * 0.5f;
            float halfWidth = _model.Width * cellSize * 0.5f;
            // Smallest zoom-out that shows the whole grid: across the full width, and vertically
            // inside the part of the screen not covered by the HUD.
            float fitWidth = (halfWidth + cameraEdgeMargin) / cam.aspect;
            float fitHeight = (halfHeight + cameraEdgeMargin) / (1f - 2f * cameraUiReserved);
            // Never zoom IN past the normal view; only zoom out when the grid needs it.
            cam.orthographicSize = Mathf.Max(cameraBaseSize, fitWidth, fitHeight);
        }
    }
}
