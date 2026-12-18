using UnityEngine;

namespace ArrowEscape.View
{
    /// <summary>Makes plain colored primitives (no collider) for the placeholder visuals.</summary>
    public static class BlockFactory
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP Lit/Unlit
        private static readonly int ColorId = Shader.PropertyToID("_Color");         // Built-in fallback
        private static MaterialPropertyBlock _mpb;
        private static Material _material;
        private static bool _warned;

        /// <summary>Shared white URP Lit material; each block is tinted with a property block.</summary>
        private static Material Material
        {
            get
            {
                if (_material == null) _material = Resources.Load<Material>("BlockMaterial");
                if (_material == null && !_warned)
                {
                    _warned = true;
                    Debug.LogWarning("BlockFactory: Assets/Resources/BlockMaterial.mat is missing; blocks may be pink in builds.");
                }
                return _material;
            }
        }

        public static GameObject Create(PrimitiveType type, string name, Transform parent, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);

            // CreatePrimitive gives Unity's old built-in default material. The editor hides that, but in a URP
            // build its shader isn't included and everything turns PINK. Use our own URP Lit material instead
            // (Assets/Resources/BlockMaterial.mat; anything in Resources always goes into the build).
            var material = Material;
            if (material != null) go.GetComponent<Renderer>().sharedMaterial = material;

            // Taps are turned into grid cells with math (GridView.WorldToGrid), so colliders aren't needed.
            Object.Destroy(go.GetComponent<Collider>());

            _mpb ??= new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(BaseColorId, color);
            _mpb.SetColor(ColorId, color);
            go.GetComponent<Renderer>().SetPropertyBlock(_mpb);
            return go;
        }
    }
}
