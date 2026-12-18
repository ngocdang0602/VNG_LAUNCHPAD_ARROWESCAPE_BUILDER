using System.Collections.Generic;
using UnityEngine;

namespace ArrowEscape.Core
{
    /// <summary>
    /// One arrow on the grid. Pure data, no MonoBehaviour.
    /// Cells[0] is the head; the rest is the body, in order, ending at the tail.
    /// A single-cell arrow is just a head.
    /// </summary>
    public sealed class Arrow
    {
        public int Id { get; }
        public Direction Direction { get; }
        public IReadOnlyList<Vector2Int> Cells { get; }

        public Vector2Int Head => Cells[0];
        public int Length => Cells.Count;

        public Arrow(int id, Direction direction, IReadOnlyList<Vector2Int> cells)
        {
            Id = id;
            Direction = direction;

            // Copy so nobody can change the arrow's shape from outside after it is placed.
            var copy = new Vector2Int[cells.Count];
            for (int i = 0; i < cells.Count; i++) copy[i] = cells[i];
            Cells = copy;
        }

        public override string ToString() => $"Arrow {Id} ({Direction}, {Length} cells, head {Head})";
    }
}
