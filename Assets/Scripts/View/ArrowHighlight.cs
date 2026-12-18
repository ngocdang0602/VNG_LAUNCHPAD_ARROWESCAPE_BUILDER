using System.Collections.Generic;
using UnityEngine;

namespace ArrowEscape.View
{
    /// <summary>
    /// Tints EVERY renderer of an arrow (body cubes, head model, line/tube skin) one colour, and puts the
    /// original colours back when removed. Works with any arrow style because it only touches the
    /// _BaseColor/_Color of each renderer's property block. Re-applied each frame, so parts created later
    /// (e.g. while the arrow slides) are tinted too.
    /// Used by GridView to mark an arrow the player tapped while it was blocked.
    /// </summary>
    public class ArrowHighlight : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly Dictionary<Renderer, Color> _original = new Dictionary<Renderer, Color>();
        private readonly List<Renderer> _buffer = new List<Renderer>();
        private MaterialPropertyBlock _mpb;
        private Color _color;
        private float _blend;           // 0 = original colours, 1 = full highlight colour
        private float _fadeSpeed = 8f;  // how fast it turns red (1 / seconds)

        public static ArrowHighlight Apply(GameObject arrow, Color color)
        {
            // TryGetComponent, not "GetComponent ?? Add": in the editor a missing component isn't a real null.
            if (!arrow.TryGetComponent<ArrowHighlight>(out var h)) h = arrow.AddComponent<ArrowHighlight>();
            h._color = color;
            h.enabled = true;
            return h;
        }

        /// <summary>Put every part back to its own colour and remove the component.</summary>
        public void Clear()
        {
            _mpb ??= new MaterialPropertyBlock();
            foreach (var pair in _original)
                if (pair.Key != null) SetColor(pair.Key, pair.Value);
            _original.Clear();
            Destroy(this);
        }

        private void LateUpdate()
        {
            _mpb ??= new MaterialPropertyBlock();
            _blend = Mathf.MoveTowards(_blend, 1f, Time.deltaTime * _fadeSpeed);

            GetComponentsInChildren(true, _buffer);
            foreach (var r in _buffer)
            {
                if (r is ParticleSystemRenderer) continue;
                if (!_original.ContainsKey(r)) _original[r] = ReadColor(r);
                SetColor(r, Color.Lerp(_original[r], _color, _blend));
            }
        }

        private Color ReadColor(Renderer r)
        {
            r.GetPropertyBlock(_mpb);
            if (_mpb.HasColor(BaseColorId)) return _mpb.GetColor(BaseColorId);
            if (_mpb.HasColor(ColorId)) return _mpb.GetColor(ColorId);
            var m = r.sharedMaterial;
            if (m != null && m.HasProperty(BaseColorId)) return m.GetColor(BaseColorId);
            if (m != null && m.HasProperty(ColorId)) return m.GetColor(ColorId);
            return Color.white;
        }

        private void SetColor(Renderer r, Color c)
        {
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, c);
            _mpb.SetColor(ColorId, c);
            r.SetPropertyBlock(_mpb);
            if (r is LineRenderer line) line.startColor = line.endColor = c; // for vertex-colour shaders
        }
    }
}
