using ArrowEscape.Core;
using ArrowEscape.View;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace ArrowEscape
{
    /// <summary>
    /// Turns a click / tap into a move: screen point -> world point -> grid cell -> arrow id -> TryMoveArrow.
    /// Tapping any cell of an arrow counts, not just the head. Uses the Input System's Pointer,
    /// which covers mouse in the editor and touch on phones.
    /// </summary>
    [RequireComponent(typeof(LevelBootstrap), typeof(GridView))]
    public class ArrowTapInput : MonoBehaviour
    {
        [SerializeField] private bool logMoves = true;

        private LevelBootstrap _bootstrap;
        private GridView _view;

        private void Awake()
        {
            _bootstrap = GetComponent<LevelBootstrap>();
            _view = GetComponent<GridView>();
        }

        private void Update()
        {
            var pointer = Pointer.current;
            if (pointer == null || !pointer.press.wasPressedThisFrame) return;
            if (UI.PauseMenu.IsPaused || UI.LevelTransition.IsPlaying) return;

            // A tap on a HUD button is not a tap on the grid.
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            var session = _bootstrap.Session;
            var cam = Camera.main;
            if (session == null || session.State != SessionState.Playing || cam == null) return;
            var model = session.Model;

            Vector2 screen = pointer.position.ReadValue();
            float depth = _view.transform.position.z - cam.transform.position.z; // distance from camera to the grid plane
            Vector3 world = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, depth));

            Vector2Int cell = _view.WorldToGrid(world);
            int id = model.GetArrowIdAt(cell);
            if (id == GridModel.Empty) return;

            // Through the session, not the model directly, so lives and win/lose are counted.
            if (!session.TryMoveArrow(id, out var result)) return;
            if (result.Outcome == MoveOutcome.Blocked) Haptics.Bump();
            if (logMoves) Debug.Log($"{result}  (lives {session.Lives}/{session.MaxLives})");
        }
    }
}
