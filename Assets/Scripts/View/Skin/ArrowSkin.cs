using System.Collections.Generic;
using UnityEngine;

namespace ArrowEscape.View.Skin
{
    /// <summary>
    /// Added automatically (by ArrowModelSkin) to every arrow object that ArrowVisual makes.
    /// It does NOT animate anything itself. Every frame it reads where ArrowVisual has put its cubes
    /// ("Head", "Nose", "Body_N"), hides them, and draws in their place:
    ///   - your 3D head model at the head, turned to face the arrow's direction
    ///   - a smooth body (3D tube or flat line) through the body pieces, with rounded corners
    /// So slide, bump, recoil and punch all work unchanged. Removing this component brings the cubes back.
    /// </summary>
    [DisallowMultipleComponent]
    public class ArrowSkin : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private ArrowModelSkin _host;
        private float _cell;
        private ArrowBodyStyle _style;
        private bool _hasHeadModel;

        private Transform _headCube, _noseCube;
        private Color _color;
        private Vector2 _dir;

        private Transform _skinRoot;
        private Transform _headModel;
        private Mesh _mesh;
        private LineRenderer _line;
        private MaterialPropertyBlock _mpb;

        private readonly List<Renderer> _hidden = new List<Renderer>();
        private int _lastChildCount = -1;

        private readonly List<Transform> _segments = new List<Transform>();
        private readonly List<Vector3> _points = new List<Vector3>();
        private readonly List<Vector3> _lastPoints = new List<Vector3>();
        private int _lastSettingsHash;

        private ArrowSkinSettings S => _host.Settings;

        public void Init(ArrowModelSkin host, float cellSize)
        {
            _host = host;
            _cell = cellSize;
            _style = S.bodyStyle;
            _hasHeadModel = S.headPrefab != null;

            _headCube = transform.Find("Head");
            _noseCube = transform.Find("Nose");
            if (_headCube == null || _noseCube == null)
            {
                Debug.LogWarning($"ArrowSkin: '{name}' has no Head/Nose child; is it an ArrowVisual?", this);
                Destroy(this);
                return;
            }

            // Take the arrow's color and direction from the cubes ArrowVisual made.
            _mpb = new MaterialPropertyBlock();
            var headRenderer = _headCube.GetComponent<Renderer>();
            headRenderer.GetPropertyBlock(_mpb);
            _color = _mpb.GetColor(BaseColorId);
            Vector3 toNose = _noseCube.localPosition - _headCube.localPosition;
            _dir = Mathf.Abs(toNose.x) > Mathf.Abs(toNose.y)
                ? new Vector2(Mathf.Sign(toNose.x), 0f)
                : new Vector2(0f, Mathf.Sign(toNose.y));

            _skinRoot = new GameObject("Skin").transform;
            _skinRoot.SetParent(transform, false);

            var material = S.bodyMaterial != null ? S.bodyMaterial : headRenderer.sharedMaterial;
            if (_style == ArrowBodyStyle.Tube)
            {
                var body = new GameObject("SkinBody", typeof(MeshFilter), typeof(MeshRenderer));
                body.transform.SetParent(_skinRoot, false);
                _mesh = new Mesh { name = "ArrowTube" };
                _mesh.MarkDynamic();
                body.GetComponent<MeshFilter>().sharedMesh = _mesh;
                var r = body.GetComponent<MeshRenderer>();
                r.sharedMaterial = material;
                Tint(r);
            }
            else
            {
                var body = new GameObject("SkinLine", typeof(LineRenderer));
                body.transform.SetParent(_skinRoot, false);
                _line = body.GetComponent<LineRenderer>();
                _line.useWorldSpace = false;
                _line.alignment = LineAlignment.View;
                _line.numCornerVertices = 6;
                _line.numCapVertices = 6;
                _line.sharedMaterial = material;
                _line.startColor = _line.endColor = _color; // for shaders that use vertex color
                Tint(_line);
            }

            if (_hasHeadModel)
            {
                _headModel = Instantiate(S.headPrefab, _skinRoot, false).transform;
                _headModel.name = "SkinHead";
                foreach (var c in _headModel.GetComponentsInChildren<Collider>()) Destroy(c); // taps use grid math
                if (S.tintHead)
                    foreach (var r in _headModel.GetComponentsInChildren<Renderer>()) Tint(r);
            }

            Refresh(); // draw right away so the cubes never show for a frame
        }

        private void LateUpdate()
        {
            if (_host != null) Refresh();
        }

        private void Refresh()
        {
            if (transform.childCount != _lastChildCount) HideOriginals();
            CollectBodyPoints();
            UpdateBody();
            UpdateHead();
        }

        /// <summary>ArrowVisual adds body cubes lazily while moving, so re-check whenever the child count changes.</summary>
        private void HideOriginals()
        {
            foreach (Transform child in transform)
            {
                if (child == _skinRoot) continue;
                bool isBody = child.name.StartsWith("Body_");
                bool isHeadPart = child == _headCube || child == _noseCube;
                if (!isBody && !(isHeadPart && _hasHeadModel)) continue; // without a head model, keep the cube head

                var r = child.GetComponent<Renderer>();
                if (r != null && r.enabled)
                {
                    r.enabled = false;
                    _hidden.Add(r);
                }
            }
            _lastChildCount = transform.childCount;
        }

        /// <summary>
        /// Rebuilds the body's center line, tail to head, from ArrowVisual's stretched body cubes.
        /// Each active cube is a straight piece: its long side minus its thickness is the piece's length.
        /// </summary>
        private void CollectBodyPoints()
        {
            _segments.Clear();
            foreach (Transform child in transform)
                if (child.gameObject.activeSelf && child.name.StartsWith("Body_")) _segments.Add(child); // in path order

            _points.Clear();
            Vector3 head = _headCube.localPosition;
            if (_segments.Count == 0) return; // 1-cell arrow: head only

            for (int k = 0; k < _segments.Count; k++)
            {
                GetEnds(_segments[k], out var a, out var b);
                if (k == 0)
                {
                    // The tail is the end farther from the next piece (or from the head if this is the only piece).
                    Vector3 next = _segments.Count > 1 ? _segments[1].localPosition : head;
                    if ((a - next).sqrMagnitude < (b - next).sqrMagnitude) (a, b) = (b, a);
                    _points.Add(a);
                    _points.Add(b);
                }
                else
                {
                    // This piece starts where the previous one ended.
                    Vector3 prev = _points[_points.Count - 1];
                    _points.Add((a - prev).sqrMagnitude < (b - prev).sqrMagnitude ? b : a);
                }
            }
        }

        private static void GetEnds(Transform piece, out Vector3 a, out Vector3 b)
        {
            Vector3 s = piece.localScale, c = piece.localPosition;
            bool horizontal = s.x >= s.y;
            float half = (Mathf.Max(s.x, s.y) - Mathf.Min(s.x, s.y)) * 0.5f; // ArrowVisual adds one thickness of overlap
            Vector3 axis = horizontal ? Vector3.right : Vector3.up;
            a = c - axis * half;
            b = c + axis * half;
        }

        private void UpdateBody()
        {
            int settingsHash = (S.bodyThickness, S.cornerRadius, S.cornerSegments, S.tubeSides, S.roundTail, S.tailCapSize).GetHashCode();
            if (settingsHash == _lastSettingsHash && SamePoints()) return;
            _lastSettingsHash = settingsHash;
            _lastPoints.Clear();
            _lastPoints.AddRange(_points);

            float thickness = S.bodyThickness * _cell;
            if (_mesh != null)
            {
                float tailRadius = !S.roundTail ? 0f
                    : S.tailCapSize > 0f ? S.tailCapSize * _cell * 0.5f
                    : thickness * 0.5f;
                TubeMeshBuilder.Build(_mesh, _points, thickness * 0.5f, S.cornerRadius * _cell, S.cornerSegments, S.tubeSides, tailRadius);
            }
            else if (_line != null)
            {
                _line.enabled = _points.Count >= 2;
                _line.widthMultiplier = thickness;
                _line.positionCount = _points.Count;
                for (int i = 0; i < _points.Count; i++) _line.SetPosition(i, _points[i]);
            }
        }

        private bool SamePoints()
        {
            if (_points.Count != _lastPoints.Count) return false;
            for (int i = 0; i < _points.Count; i++)
                if ((_points[i] - _lastPoints[i]).sqrMagnitude > 1e-10f) return false;
            return true;
        }

        private void UpdateHead()
        {
            if (_headModel == null) return;

            // Model's tip points +Y; turn it to the arrow's direction (Up 0, Right -90, Down 180, Left 90).
            float angle = Mathf.Atan2(-_dir.x, _dir.y) * Mathf.Rad2Deg;
            _headModel.localRotation = Quaternion.Euler(0f, 0f, angle) * Quaternion.Euler(S.headRotationOffset);
            _headModel.localPosition = _headCube.localPosition
                                       + (Vector3)(_dir * (S.headForwardOffset * _cell))
                                       + new Vector3(0f, 0f, S.headDepthOffset * _cell);
            _headModel.localScale = Vector3.one * (S.headScale * _cell);
        }

        private void Tint(Renderer r)
        {
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, _color);
            _mpb.SetColor(ColorId, _color);
            r.SetPropertyBlock(_mpb);
        }

        private void OnDestroy()
        {
            // Fall back to the original cubes.
            foreach (var r in _hidden)
                if (r != null) r.enabled = true;
            _hidden.Clear();

            if (_skinRoot != null) Destroy(_skinRoot.gameObject);
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
