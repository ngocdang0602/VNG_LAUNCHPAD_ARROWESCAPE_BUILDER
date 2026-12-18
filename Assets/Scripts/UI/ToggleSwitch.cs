using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArrowEscape.UI
{
    /// <summary>
    /// A sliding on/off switch (pill-shaped track + round knob), like a phone settings toggle.
    ///
    /// How it works:
    ///   - This object is the TRACK. Its Image is the pill background and catches the tap
    ///     (IPointerClickHandler: taps on the knob child bubble up to here too).
    ///   - The KNOB is a child RectTransform, anchored in the middle. We only move its X:
    ///     left end when off, right end when on.
    ///   - A value _t goes 0 (off) -> 1 (on) over 'duration' seconds; every frame we place the knob
    ///     and blend the colors from _t. Using unscaled time keeps it moving while the game is
    ///     paused (Time.timeScale = 0), which is exactly when the pause menu is open.
    ///
    /// Use IsOn (fires onValueChanged) for player actions, SetIsOnWithoutNotify to show a saved value.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class ToggleSwitch : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private bool isOn = true;
        [SerializeField] private bool interactable = true;

        [Header("Parts")]
        [Tooltip("The pill background (usually this object's Image).")]
        [SerializeField] private Graphic track;
        [Tooltip("The round knob that slides. A child of this object, anchored in the middle.")]
        [SerializeField] private RectTransform knob;
        [Tooltip("Optional: the knob's Image, if you want its color to change too.")]
        [SerializeField] private Graphic knobGraphic;

        [Header("Optional icons (e.g. speaker / muted speaker)")]
        [SerializeField] private GameObject onIcon;
        [SerializeField] private GameObject offIcon;

        [Header("Look")]
        [SerializeField] private Color trackOnColor = new Color(0.30f, 0.80f, 0.42f);
        [SerializeField] private Color trackOffColor = new Color(0.55f, 0.57f, 0.62f);
        [SerializeField] private Color knobOnColor = Color.white;
        [SerializeField] private Color knobOffColor = Color.white;
        [Tooltip("Gap between the knob and the track's ends, in UI pixels.")]
        [SerializeField] private float padding = 6f;
        [Tooltip("Seconds for the knob to slide across.")]
        [SerializeField] private float duration = 0.15f;

        [Space]
        public UnityEvent<bool> onValueChanged = new UnityEvent<bool>();

        private float _t; // 0 = off position, 1 = on position (animated toward isOn)

        public bool IsOn
        {
            get => isOn;
            set
            {
                if (isOn == value) return;
                isOn = value;
                onValueChanged.Invoke(isOn);
            }
        }

        /// <summary>Show a value without telling listeners (e.g. the saved setting when the menu opens).</summary>
        public void SetIsOnWithoutNotify(bool value, bool animate = false)
        {
            if (isOn == value) return; // don't interrupt a slide that's already heading there
            isOn = value;
            if (!animate) Snap();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!interactable || eventData.button != PointerEventData.InputButton.Left) return;
            IsOn = !IsOn;
        }

        private void OnEnable() => Snap();

        private void Update()
        {
            float target = isOn ? 1f : 0f;
            if (Mathf.Approximately(_t, target)) return;

            _t = duration <= 0f ? target : Mathf.MoveTowards(_t, target, Time.unscaledDeltaTime / duration);
            Apply(Mathf.SmoothStep(0f, 1f, _t)); // ease in and out
        }

        private void Snap()
        {
            _t = isOn ? 1f : 0f;
            Apply(_t);
        }

        private void Apply(float t)
        {
            if (knob != null)
            {
                var self = (RectTransform)transform;
                float travel = Mathf.Max(0f, self.rect.width * 0.5f - padding - knob.rect.width * 0.5f);
                knob.anchoredPosition = new Vector2(Mathf.Lerp(-travel, travel, t), knob.anchoredPosition.y);
            }
            if (track != null) track.color = Color.Lerp(trackOffColor, trackOnColor, t);
            if (knobGraphic != null) knobGraphic.color = Color.Lerp(knobOffColor, knobOnColor, t);
            if (onIcon != null) onIcon.SetActive(t >= 0.5f);
            if (offIcon != null) offIcon.SetActive(t < 0.5f);
        }

        // Keep the knob in the right place when the layout changes size, and preview in the editor.
        private void OnRectTransformDimensionsChange() => Apply(_t);

#if UNITY_EDITOR
        // Changing objects directly inside OnValidate makes Unity warn, so preview one editor tick later.
        private void OnValidate() => UnityEditor.EditorApplication.delayCall += () => { if (this != null) Snap(); };
#endif
    }
}
