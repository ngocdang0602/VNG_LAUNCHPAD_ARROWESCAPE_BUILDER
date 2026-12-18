using System;
using System.Collections.Generic;
using UnityEngine;

namespace ArrowEscape.View.Skin
{
    public enum ArrowBodyStyle
    {
        /// <summary>Round 3D tube with rounded corners.</summary>
        Tube,
        /// <summary>Flat ribbon facing the camera, like a 2D line.</summary>
        FlatLine
    }

    [Serializable]
    public class ArrowSkinSettings
    {
        [Header("Head (your 3D arrow tip)")]
        [Tooltip("Your arrow-head prefab or model. Model it with the tip pointing +Y, pivot where it meets the body. Empty = keep the cube head.")]
        public GameObject headPrefab;
        [Tooltip("Extra rotation if the tip doesn't point +Y. If it points +Z (common from Blender), try (-90, 0, 0).")]
        public Vector3 headRotationOffset;
        [Tooltip("Size in cells (1 = the model's own size x cell size).")]
        public float headScale = 1f;
        [Tooltip("Moves the head along its direction, in cells, to line it up with the body.")]
        public float headForwardOffset;
        [Tooltip("Moves the head toward (-) or away from (+) the camera, in cells.")]
        public float headDepthOffset;
        [Tooltip("Color the head with the arrow's color. Turn off to keep your model's own material colors.")]
        public bool tintHead = true;

        [Header("Body")]
        [Tooltip("Applies to arrows spawned after the change (press R to reload the level).")]
        public ArrowBodyStyle bodyStyle = ArrowBodyStyle.Tube;
        [Tooltip("Empty = the same URP Lit material the cubes use. Colored per arrow through _BaseColor.")]
        public Material bodyMaterial;
        [Tooltip("In cells.")]
        [Range(0.05f, 1f)] public float bodyThickness = 0.3f;
        [Tooltip("Roundness of bends, in cells.")]
        [Range(0f, 0.5f)] public float cornerRadius = 0.35f;
        [Range(1, 16)] public int cornerSegments = 6;
        [Range(3, 32)] public int tubeSides = 12;

        [Header("Tail end (Tube style)")]
        [Tooltip("Round the end of the tail instead of cutting it flat.")]
        public bool roundTail = true;
        [Tooltip("Diameter of the round tail end, in cells. 0 = same as Body Thickness (a smooth rounded end). " +
                 "Bigger = a ball at the tail.")]
        [Range(0f, 1f)] public float tailCapSize;
    }

    /// <summary>
    /// Test switch for 3D arrows. Add it next to GridView (on the same GameObject).
    /// It leaves every existing script alone: it finds each ArrowVisual and adds an ArrowSkin to it,
    /// which hides the cubes and draws your model + a smooth body in the same place.
    /// Disable or remove this component (even during Play) to go straight back to the cubes.
    /// </summary>
    [RequireComponent(typeof(GridView))]
    public class ArrowModelSkin : MonoBehaviour
    {
        [SerializeField] private ArrowSkinSettings settings = new ArrowSkinSettings();

        public ArrowSkinSettings Settings => settings;

        private GridView _view;
        private readonly List<ArrowVisual> _found = new List<ArrowVisual>();

        private void Awake() => _view = GetComponent<GridView>();

        private void LateUpdate()
        {
            // New arrows appear on level load / restart / debug add, so look every frame (cheap for a few dozen).
            GetComponentsInChildren(false, _found);
            foreach (var visual in _found)
            {
                if (visual.TryGetComponent<ArrowSkin>(out _)) continue;
                visual.gameObject.AddComponent<ArrowSkin>().Init(this, _view.CellSize);
            }
        }

        private void OnDisable()
        {
            // Fallback: removing the skins brings the original cubes back.
            foreach (var skin in GetComponentsInChildren<ArrowSkin>(true)) Destroy(skin);
        }
    }
}
