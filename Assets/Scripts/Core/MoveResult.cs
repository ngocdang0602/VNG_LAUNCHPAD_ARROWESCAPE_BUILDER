namespace ArrowEscape.Core
{
    public enum MoveOutcome
    {
        /// <summary>Nothing in the way: the arrow leaves the grid.</summary>
        Escaped,
        /// <summary>Something is in the way: the arrow bumps it and goes back.</summary>
        Blocked
    }

    /// <summary>What happens when an arrow is tapped. Made by GridModel.CheckMove / TryMoveArrow.</summary>
    public readonly struct MoveResult
    {
        public readonly Arrow Arrow;
        public readonly MoveOutcome Outcome;

        /// <summary>
        /// Empty cells in front of the head before the blocker (Blocked) or before the grid edge (Escaped).
        /// The view uses it to know how far to slide.
        /// </summary>
        public readonly int FreeSteps;

        /// <summary>Id of the arrow in the way, or GridModel.Empty when escaped.</summary>
        public readonly int BlockerId;

        public MoveResult(Arrow arrow, MoveOutcome outcome, int freeSteps, int blockerId)
        {
            Arrow = arrow;
            Outcome = outcome;
            FreeSteps = freeSteps;
            BlockerId = blockerId;
        }

        public override string ToString() => Outcome == MoveOutcome.Escaped
            ? $"Arrow {Arrow.Id} escaped ({FreeSteps} free cells to the edge)"
            : $"Arrow {Arrow.Id} blocked by arrow {BlockerId} after {FreeSteps} free cells";
    }
}
