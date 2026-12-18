using System;

namespace ArrowEscape.Core
{
    public enum SessionState
    {
        Playing,
        Won,
        Lost
    }

    /// <summary>
    /// The rules of one attempt at a level, on top of the GridModel:
    /// every blocked tap costs a life, 0 lives = Lost, clock runs out = Lost, empty grid = Won.
    /// Pure C#: the HUD and input only read it and call TryMoveArrow.
    /// Restarting a level makes a new session (and a new model), so nothing needs resetting.
    /// </summary>
    public sealed class GameSession : IDisposable
    {
        public GridModel Model { get; }
        public int MaxLives { get; }
        public int Lives { get; private set; }
        public int Moves { get; private set; }      // taps on arrows, blocked ones included
        public int Mistakes { get; private set; }   // blocked taps
        public float ElapsedSeconds { get; private set; } // time spent playing; stops when won or lost
        public float TimeLimitSeconds { get; }             // 0 = no limit
        public bool HasTimeLimit => TimeLimitSeconds > 0f;
        /// <summary>Countdown: time left before the level is lost (0 when there's no limit; check HasTimeLimit).</summary>
        public float RemainingSeconds => HasTimeLimit ? Math.Max(0f, TimeLimitSeconds - ElapsedSeconds) : 0f;
        public bool TimeRanOut { get; private set; }       // true when Lost because the clock hit 0 (not out of lives)

        // ---- Combo: arrows cleared in quick succession. A blocked tap or waiting too long resets it.
        public float ComboWindowSeconds { get; }          // max gap between two escapes to keep the combo going
        public int Combo { get; private set; }            // 0 = no combo; first escape = 1, next quick one = 2...
        public int BestCombo { get; private set; }
        /// <summary>1 right after an escape, draining to 0 when the combo is about to drop (for a timer bar).</summary>
        public float ComboTimeLeft01 => Combo > 0 && ComboWindowSeconds > 0f
            ? Math.Max(0f, Math.Min(1f, 1f - (ElapsedSeconds - _lastEscapeTime) / ComboWindowSeconds))
            : 0f;
        /// <summary>New combo value, and the arrow that raised it (null when the combo breaks).</summary>
        public event Action<int, Arrow> ComboChanged;
        private float _lastEscapeTime;
        public SessionState State { get; private set; } = SessionState.Playing;

        public event Action<int> LivesChanged;            // new number of lives
        public event Action<SessionState> StateChanged;   // fired once, when the level is won or lost

        public GameSession(GridModel model, int lives, float timeLimitSeconds = 0f, float comboWindowSeconds = 1.5f)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            MaxLives = Math.Max(1, lives);
            TimeLimitSeconds = Math.Max(0f, timeLimitSeconds);
            ComboWindowSeconds = Math.Max(0f, comboWindowSeconds);
            Lives = MaxLives;

            Model.ArrowBlocked += OnArrowBlocked;
            Model.ArrowEscaped += OnArrowEscaped;
            Model.ArrowRemoved += OnArrowRemoved;
        }

        /// <summary>The player's move. Ignored (returns false) once the level is won or lost.</summary>
        public bool TryMoveArrow(int arrowId, out MoveResult result)
        {
            result = default;
            if (State != SessionState.Playing) return false;
            if (!Model.TryMoveArrow(arrowId, out result)) return false; // the model fires the events below
            Moves++;
            return true;
        }

        /// <summary>Advances the level clock. Call once per frame; it only counts while Playing. Hitting the limit = Lost.</summary>
        public void Tick(float deltaSeconds)
        {
            if (State != SessionState.Playing || deltaSeconds <= 0f) return;
            ElapsedSeconds += deltaSeconds;

            // Too slow: the combo drops.
            if (Combo > 0 && ElapsedSeconds - _lastEscapeTime > ComboWindowSeconds) SetCombo(0, null);

            if (HasTimeLimit && ElapsedSeconds >= TimeLimitSeconds)
            {
                ElapsedSeconds = TimeLimitSeconds; // stats show exactly the limit, not a frame past it
                TimeRanOut = true;
                SetState(SessionState.Lost);
            }
        }

        private void OnArrowBlocked(MoveResult result)
        {
            if (State != SessionState.Playing) return;

            Mistakes++;
            if (Combo > 0) SetCombo(0, null); // a wrong tap breaks the combo
            Lives--;
            LivesChanged?.Invoke(Lives);
            if (Lives <= 0) SetState(SessionState.Lost);
        }

        private void OnArrowEscaped(MoveResult result)
        {
            if (State == SessionState.Playing)
            {
                bool quick = Combo > 0 && ElapsedSeconds - _lastEscapeTime <= ComboWindowSeconds;
                _lastEscapeTime = ElapsedSeconds;
                SetCombo(quick ? Combo + 1 : 1, result.Arrow);
            }
            CheckWin();
        }

        private void SetCombo(int value, Arrow arrow)
        {
            Combo = value;
            if (Combo > BestCombo) BestCombo = Combo;
            ComboChanged?.Invoke(Combo, arrow);
        }
        private void OnArrowRemoved(Arrow arrow) => CheckWin(); // debug removal can also clear the grid

        private void CheckWin()
        {
            if (State == SessionState.Playing && Model.ArrowCount == 0) SetState(SessionState.Won);
        }

        private void SetState(SessionState state)
        {
            State = state;
            StateChanged?.Invoke(state);
        }

        public void Dispose()
        {
            Model.ArrowBlocked -= OnArrowBlocked;
            Model.ArrowEscaped -= OnArrowEscaped;
            Model.ArrowRemoved -= OnArrowRemoved;
        }
    }
}
