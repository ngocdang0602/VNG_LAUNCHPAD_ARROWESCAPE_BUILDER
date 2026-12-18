using UnityEngine;

namespace ArrowEscape.Core
{
    /// <summary>The direction an arrow's head points, and the way it slides out.</summary>
    public enum Direction
    {
        Up,
        Down,
        Left,
        Right
    }

    public static class DirectionExtensions
    {
        /// <summary>One grid step in this direction. Grid coordinates: x grows right, y grows up, (0,0) is bottom-left.</summary>
        public static Vector2Int ToOffset(this Direction direction)
        {
            return direction switch
            {
                Direction.Up => Vector2Int.up,
                Direction.Down => Vector2Int.down,
                Direction.Left => Vector2Int.left,
                Direction.Right => Vector2Int.right,
                _ => Vector2Int.zero
            };
        }
    }
}
