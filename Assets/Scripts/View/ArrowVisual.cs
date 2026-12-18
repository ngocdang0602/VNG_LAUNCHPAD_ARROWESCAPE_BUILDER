using System;
using System.Collections;
using System.Collections.Generic;
using ArrowEscape.Core;
using UnityEngine;

namespace ArrowEscape.View
{
    /// <summary>Tuning for how arrows move. Shown in GridView's Inspector. Distances are in cells.</summary>
    [Serializable]
    public class ArrowMotionSettings
    {
        [Tooltip("Speed when an arrow starts moving (cells per second).")]
        public float startSpeed = 8f;
        [Tooltip("How quickly it speeds up (cells per second, per second).")]
        public float acceleration = 60f;

        [Header("Tap response")]
        [Tooltip("The instant it's tapped, the arrow pulls back this far (cells) before shooting forward. 0 = off.")]
        public float anticipationDistance = 0.12f;
        [Tooltip("Seconds for that pull-back. Keep it tiny so it feels instant.")]
        public float anticipationTime = 0.05f;
        [Tooltip("On tap the whole arrow shrinks to this size and springs back (1 = off).")]
        [Range(0.5f, 1f)] public float tapSquash = 0.85f;
        [Tooltip("Sideways shake on tap, in cells (0 = off).")]
        public float tapShake = 0.06f;
        [Tooltip("How many side-to-side wiggles.")]
        public int tapShakeCount = 3;
        [Tooltip("Seconds for the squash + shake.")]
        public float tapFeelTime = 0.2f;

        [Header("Bump when blocked")]
        [Tooltip("How far past its last free cell the head goes to hit the blocker.")]
        public float hitDistance = 0.35f;
        [Tooltip("How far it bounces back right after the hit.")]
        public float recoilDistance = 0.3f;
        public float recoilTime = 0.08f;
        [Tooltip("Speed going back to its starting place (cells per second).")]
        public float returnSpeed = 10f;
        public float minReturnTime = 0.12f;

        [Header("Blocker reaction")]
        [Tooltip("How far the arrow that got hit is nudged.")]
        public float punchDistance = 0.12f;
        public float punchTime = 0.15f;
    }

    /// <summary>
    /// Draws one arrow and animates it. The arrow is drawn as a snake along a path:
    /// tail -> ... -> head -> straight on in its direction. Moving the arrow just means sliding a
    /// window of fixed length along that path, so bent arrows follow their own body like a train.
    /// All positions are local to the GridView, in world units.
    /// </summary>
    public class ArrowVisual : MonoBehaviour
    {
        public int ArrowId { get; private set; }
        public bool IsMoving => _moveRoutine != null;

        private Vector3[] _path;       // tail first, head at index length-1, then one step ahead (extended forever by math)
        private float _cell;
        private float _bodyLength;     // tail-to-head distance along the path
        private float _thickness;
        private float _headSize;
        private Vector3 _dir;
        private Color _color;
        private ArrowMotionSettings _motion;

        private float _offset;         // how far along the path the arrow has moved from its start

        private Transform _head;
        private Transform _nose;
        private readonly List<Transform> _segments = new List<Transform>();
        private readonly List<Vector3> _points = new List<Vector3>();

        private Coroutine _moveRoutine;
        private Coroutine _punchRoutine;
        private Coroutine _tapRoutine;

        // The root transform is shared by three effects; ApplyRoot() combines them.
        private Vector3 _punchOffset;  // nudge when another arrow hits this one
        private Vector3 _tapShakeOffset;
        private float _tapScale = 1f;
        private Vector3 _tapPivot;     // scale around the arrow's middle, not the grid's corner

        public void Init(Arrow arrow, float cellSize, float thickness, float headSize,
                         Color color, Color noseColor, ArrowMotionSettings motion)
        {
            ArrowId = arrow.Id;
            _cell = cellSize;
            _thickness = thickness * cellSize;
            _headSize = headSize * cellSize;
            _color = color;
            _motion = motion;
            _dir = (Vector2)arrow.Direction.ToOffset();

            int n = arrow.Length;
            _path = new Vector3[n + 1];
            for (int i = 0; i < n; i++) _path[i] = CellToLocal(arrow.Cells[n - 1 - i]); // Cells is head-first, path is tail-first
            _path[n] = CellToLocal(arrow.Head + arrow.Direction.ToOffset());
            _bodyLength = (n - 1) * cellSize;

            _head = BlockFactory.Create(PrimitiveType.Cube, "Head", transform, color).transform;
            _head.localScale = Vector3.one * _headSize;
            _nose = BlockFactory.Create(PrimitiveType.Cube, "Nose", transform, noseColor).transform;
            _nose.localScale = Vector3.one * (_headSize * 0.4f);

            Render();
        }

        // ---------------------------------------------------------------- animations

        /// <summary>Slide out along the path, speeding up, then destroy this object.</summary>
        public void PlayEscape(float travelCells)
        {
            StopMove();
            PlayTapFeel();
            _moveRoutine = StartCoroutine(EscapeRoutine(travelCells * _cell));
        }

        /// <summary>Slide forward, hit the blocker, bounce back a little, then return to the start.</summary>
        public void PlayBump(int freeSteps, Action onImpact)
        {
            StopMove();
            PlayTapFeel();
            _moveRoutine = StartCoroutine(BumpRoutine((freeSteps + _motion.hitDistance) * _cell, onImpact));
        }

        /// <summary>Small nudge in a direction and back, for the arrow that got hit.</summary>
        public void Punch(Vector2Int direction)
        {
            if (_punchRoutine != null) StopCoroutine(_punchRoutine);
            _punchRoutine = StartCoroutine(PunchRoutine((Vector2)direction * (_motion.punchDistance * _cell)));
        }

        private IEnumerator EscapeRoutine(float target)
        {
            yield return Anticipate();
            yield return MoveForwardTo(target);
            Destroy(gameObject);
        }

        private IEnumerator BumpRoutine(float contact, Action onImpact)
        {
            yield return Anticipate();
            yield return MoveForwardTo(contact);
            onImpact?.Invoke();

            float recoilTo = contact - _motion.recoilDistance * _cell;
            yield return Tween(_offset, recoilTo, _motion.recoilTime, EaseOutQuad);

            float returnTime = Mathf.Max(_motion.minReturnTime, Mathf.Abs(recoilTo) / (_motion.returnSpeed * _cell));
            yield return Tween(_offset, 0f, returnTime, EaseInOutQuad);

            _moveRoutine = null;
        }

        /// <summary>
        /// Wind-up: a tiny pull back along its own path the moment it's tapped (starts this same frame),
        /// like a spring being pressed. Moves the whole snake, so the 3D skin follows too.
        /// </summary>
        private IEnumerator Anticipate()
        {
            if (_motion.anticipationDistance <= 0f || _motion.anticipationTime <= 0f) yield break;
            yield return Tween(_offset, _offset - _motion.anticipationDistance * _cell, _motion.anticipationTime, EaseOutQuad);
        }

        /// <summary>Accelerates forward from the current position until 'target' is reached.</summary>
        private IEnumerator MoveForwardTo(float target)
        {
            float speed = _motion.startSpeed * _cell;
            while (_offset < target)
            {
                speed += _motion.acceleration * _cell * Time.deltaTime;
                _offset = Mathf.Min(target, _offset + speed * Time.deltaTime);
                Render();
                yield return null;
            }
        }

        private IEnumerator Tween(float from, float to, float duration, Func<float, float> ease)
        {
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                _offset = Mathf.LerpUnclamped(from, to, ease(Mathf.Clamp01(t / duration)));
                Render();
                yield return null;
            }
            _offset = to;
            Render();
        }

        private IEnumerator PunchRoutine(Vector3 push)
        {
            float t = 0f;
            while (t < _motion.punchTime)
            {
                t += Time.deltaTime;
                _punchOffset = push * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / _motion.punchTime));
                ApplyRoot();
                yield return null;
            }
            _punchOffset = Vector3.zero;
            ApplyRoot();
            _punchRoutine = null;
        }

        /// <summary>
        /// The "press": runs alongside the movement. The whole arrow (3D skin included) shrinks and springs
        /// back around its own middle, while wiggling sideways (across its direction), the wiggle dying out.
        /// </summary>
        private void PlayTapFeel()
        {
            if (_tapRoutine != null) StopCoroutine(_tapRoutine);
            _tapRoutine = StartCoroutine(TapFeelRoutine());
        }

        private IEnumerator TapFeelRoutine()
        {
            // Middle of the body right now (tail end to head end), in this object's local space.
            _tapPivot = (Eval(_offset) + Eval(_offset + _bodyLength)) * 0.5f;
            var side = new Vector3(-_dir.y, _dir.x, 0f); // perpendicular to the arrow's direction
            float duration = Mathf.Max(0.01f, _motion.tapFeelTime);

            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float k = t / duration;
                _tapScale = 1f - (1f - _motion.tapSquash) * Mathf.Sin(Mathf.PI * k);
                _tapShakeOffset = side * (Mathf.Sin(k * _motion.tapShakeCount * 2f * Mathf.PI) * _motion.tapShake * _cell * (1f - k));
                ApplyRoot();
                yield return null;
            }

            _tapScale = 1f;
            _tapShakeOffset = Vector3.zero;
            ApplyRoot();
            _tapRoutine = null;
        }

        /// <summary>Scale around _tapPivot, plus the punch and shake offsets.</summary>
        private void ApplyRoot()
        {
            transform.localScale = Vector3.one * _tapScale;
            transform.localPosition = _tapPivot * (1f - _tapScale) + _punchOffset + _tapShakeOffset;
        }

        private void StopMove()
        {
            if (_moveRoutine != null) StopCoroutine(_moveRoutine);
            _moveRoutine = null;
        }

        private static float EaseOutQuad(float t) => 1f - (1f - t) * (1f - t);
        private static float EaseInOutQuad(float t) => t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;

        // ---------------------------------------------------------------- drawing

        /// <summary>
        /// Places the blocks for the current offset: the body covers the path from
        /// 'offset' (tail) to 'offset + bodyLength' (head). One stretched cube per straight piece.
        /// </summary>
        private void Render()
        {
            float a0 = _offset;
            float a1 = _offset + _bodyLength;

            // Points along the visible part of the path: tail end, every path corner in between, head end.
            _points.Clear();
            _points.Add(Eval(a0));
            for (int k = Mathf.Max(0, Mathf.FloorToInt(a0 / _cell) + 1); k < _path.Length && k * _cell < a1 - 0.0001f; k++)
                _points.Add(_path[k]);
            _points.Add(Eval(a1));

            int used = 0;
            for (int j = 0; j < _points.Count - 1; j++)
            {
                Vector3 a = _points[j], b = _points[j + 1];
                Vector3 d = b - a;
                float len = d.magnitude;
                if (len < 0.0001f) continue;

                var seg = GetSegment(used++);
                seg.localPosition = (a + b) * 0.5f;
                // Stretch by one thickness so neighbouring pieces overlap and corners look filled.
                seg.localScale = Mathf.Abs(d.x) >= Mathf.Abs(d.y)
                    ? new Vector3(len + _thickness, _thickness, _thickness)
                    : new Vector3(_thickness, len + _thickness, _thickness);
            }
            for (int j = used; j < _segments.Count; j++) _segments[j].gameObject.SetActive(false);

            var headPos = Eval(a1);
            _head.localPosition = headPos;
            _nose.localPosition = headPos + _dir * (_headSize * 0.5f) + new Vector3(0f, 0f, -_headSize * 0.5f);
        }

        /// <summary>Point at a distance along the path. Past the end it keeps going straight; before the start it goes backwards.</summary>
        private Vector3 Eval(float distance)
        {
            float a = distance / _cell;
            int i = Mathf.Clamp(Mathf.FloorToInt(a), 0, _path.Length - 2);
            return Vector3.LerpUnclamped(_path[i], _path[i + 1], a - i);
        }

        private Transform GetSegment(int index)
        {
            while (_segments.Count <= index)
                _segments.Add(BlockFactory.Create(PrimitiveType.Cube, $"Body_{_segments.Count}", transform, _color).transform);

            var seg = _segments[index];
            seg.gameObject.SetActive(true);
            return seg;
        }

        private Vector3 CellToLocal(Vector2Int c) => new Vector3(c.x * _cell, c.y * _cell, 0f);
    }
}
