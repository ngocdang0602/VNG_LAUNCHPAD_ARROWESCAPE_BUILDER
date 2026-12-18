using System;
using System.Collections.Generic;
using UnityEngine;

namespace ArrowEscape.Core
{
    /// <summary>
    /// The board: a width x height grid where each cell is empty or holds one arrow's id.
    /// Pure C# (no MonoBehaviour), so the game rules, a solver and tests can all use it
    /// without any GameObjects. The view listens to ArrowAdded / ArrowRemoved and draws.
    /// </summary>
    public sealed class GridModel
    {
        public const int Empty = -1;

        public int Width { get; }
        public int Height { get; }

        public event Action<Arrow> ArrowAdded;
        /// <summary>Arrow taken off instantly (editing / debug). Views should just delete it.</summary>
        public event Action<Arrow> ArrowRemoved;
        /// <summary>Arrow was tapped and left the grid. Its cells are already free. Views animate it out.</summary>
        public event Action<MoveResult> ArrowEscaped;
        /// <summary>Arrow was tapped but something is in the way. Nothing changed. Views play a bump.</summary>
        public event Action<MoveResult> ArrowBlocked;

        private readonly int[,] _cells;
        private readonly Dictionary<int, Arrow> _arrows = new Dictionary<int, Arrow>();
        private int _nextId;

        public IReadOnlyCollection<Arrow> Arrows => _arrows.Values;
        public int ArrowCount => _arrows.Count;

        public GridModel(int width, int height)
        {
            if (width <= 0 || height <= 0)
                throw new ArgumentException($"Grid size must be positive, got {width}x{height}");

            Width = width;
            Height = height;
            _cells = new int[width, height];
            for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                _cells[x, y] = Empty;
        }

        public bool IsInside(Vector2Int p) => p.x >= 0 && p.y >= 0 && p.x < Width && p.y < Height;

        public bool IsEmpty(Vector2Int p) => IsInside(p) && _cells[p.x, p.y] == Empty;

        /// <summary>Id of the arrow on this cell, or Empty (also for cells outside the grid).</summary>
        public int GetArrowIdAt(Vector2Int p) => IsInside(p) ? _cells[p.x, p.y] : Empty;

        public bool TryGetArrow(int id, out Arrow arrow) => _arrows.TryGetValue(id, out arrow);

        public bool TryGetArrowAt(Vector2Int p, out Arrow arrow)
        {
            arrow = null;
            int id = GetArrowIdAt(p);
            return id != Empty && _arrows.TryGetValue(id, out arrow);
        }

        /// <summary>
        /// Checks the shape and places the arrow. Returns false (and leaves the grid untouched)
        /// if the shape is invalid; <paramref name="error"/> says why.
        /// </summary>
        public bool TryAddArrow(Direction direction, IReadOnlyList<Vector2Int> cells, out Arrow arrow, out string error)
        {
            arrow = null;
            error = Validate(direction, cells);
            if (error != null) return false;

            arrow = new Arrow(_nextId++, direction, cells);
            foreach (var c in arrow.Cells) _cells[c.x, c.y] = arrow.Id;
            _arrows.Add(arrow.Id, arrow);

            ArrowAdded?.Invoke(arrow);
            return true;
        }

        /// <summary>Takes the arrow off the grid instantly. Returns false if no arrow has that id.</summary>
        public bool RemoveArrow(int id)
        {
            if (!_arrows.TryGetValue(id, out var arrow)) return false;
            TakeOff(arrow);
            ArrowRemoved?.Invoke(arrow);
            return true;
        }

        /// <summary>
        /// The game move: the player taps an arrow. If the way ahead is clear the arrow is removed
        /// (ArrowEscaped), otherwise nothing changes (ArrowBlocked). Returns false if no arrow has that id.
        /// </summary>
        public bool TryMoveArrow(int id, out MoveResult result)
        {
            result = default;
            if (!_arrows.TryGetValue(id, out var arrow)) return false;

            result = CheckMove(arrow);
            if (result.Outcome == MoveOutcome.Escaped)
            {
                TakeOff(arrow);
                ArrowEscaped?.Invoke(result);
            }
            else
            {
                ArrowBlocked?.Invoke(result);
            }
            return true;
        }

        /// <summary>
        /// Looks at the cells in front of the head, one by one, until the grid edge.
        /// Changes nothing, so a solver or a hint system can call it freely.
        /// </summary>
        public MoveResult CheckMove(Arrow arrow)
        {
            var step = arrow.Direction.ToOffset();
            var p = arrow.Head + step;
            int free = 0;

            while (IsInside(p))
            {
                int id = _cells[p.x, p.y];
                if (id != Empty && (id != arrow.Id || HitsOwnBody(arrow, p, free + 1)))
                    return new MoveResult(arrow, MoveOutcome.Blocked, free, id);

                free++;
                p += step;
            }
            return new MoveResult(arrow, MoveOutcome.Escaped, free, Empty);
        }

        /// <summary>
        /// The body follows the head like a snake, so a cell of its own body that lies ahead is only
        /// in the way if that part of the body hasn't moved off it yet when the head gets there.
        /// After the head moves 'steps' cells, the last 'steps' cells of the body (from the tail) are free.
        /// </summary>
        private static bool HitsOwnBody(Arrow arrow, Vector2Int cell, int steps)
        {
            for (int i = 0; i < arrow.Cells.Count; i++)
            {
                if (arrow.Cells[i] != cell) continue;
                int distanceFromTail = arrow.Cells.Count - 1 - i;
                return distanceFromTail >= steps;
            }
            return false;
        }

        private void TakeOff(Arrow arrow)
        {
            foreach (var c in arrow.Cells) _cells[c.x, c.y] = Empty;
            _arrows.Remove(arrow.Id);
        }

        public void Clear()
        {
            var ids = new List<int>(_arrows.Keys);
            foreach (int id in ids) RemoveArrow(id);
        }

        /// <summary>Returns null if the arrow can be placed, otherwise a readable reason.</summary>
        private string Validate(Direction direction, IReadOnlyList<Vector2Int> cells)
        {
            if (cells == null || cells.Count == 0) return "arrow has no cells";

            var seen = new HashSet<Vector2Int>();
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                if (!IsInside(c)) return $"cell {c} is outside the {Width}x{Height} grid";
                if (!seen.Add(c)) return $"cell {c} is listed twice";
                if (_cells[c.x, c.y] != Empty) return $"cell {c} is already taken by arrow {_cells[c.x, c.y]}";

                // Body cells must form a connected line: each cell touches the previous one (no diagonals).
                if (i > 0)
                {
                    var d = c - cells[i - 1];
                    if (Mathf.Abs(d.x) + Mathf.Abs(d.y) != 1)
                        return $"cell {c} does not touch the previous cell {cells[i - 1]}";
                }
            }

            // The head can't point straight back into its own neck.
            if (cells.Count > 1 && cells[1] == cells[0] + direction.ToOffset())
                return $"head at {cells[0]} points {direction} into its own body";

            return null;
        }
    }
}
