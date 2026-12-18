using System.Collections.Generic;
using System.Text;
using ArrowEscape.Core;

namespace ArrowEscape.Level
{
    /// <summary>What the solver found out about a level.</summary>
    public sealed class SolveReport
    {
        public bool Solvable;
        public int ArrowCount;

        /// <summary>Arrows that can escape on the very first tap. Fewer = harder to find a start.</summary>
        public int FreeAtStart;

        /// <summary>
        /// Rounds of "remove every arrow that is free right now" until the grid is empty.
        /// More layers = longer chains of "this one first, then that one".
        /// </summary>
        public int Layers;

        public readonly List<int> LayerSizes = new List<int>();

        /// <summary>A valid tap order (arrow indices as in the level file).</summary>
        public readonly List<int> SolutionOrder = new List<int>();

        /// <summary>Arrows left when nothing could move (empty if solvable).</summary>
        public readonly List<int> StuckArrows = new List<int>();

        /// <summary>Per arrow index: the layer (0-based) it gets freed in, or -1 if never.</summary>
        public int[] LayerOfArrow = new int[0];

        /// <summary>Removing an arrow never blocks another, so a perfect player taps each arrow exactly once.</summary>
        public int MinTaps => Solvable ? ArrowCount : -1;

        /// <summary>Average number of free arrows per round. Lower = fewer safe choices each turn.</summary>
        public float AverageFreePerLayer => Layers == 0 ? 0f : SolutionOrder.Count / (float)Layers;

        public string Summary()
        {
            var sb = new StringBuilder();
            if (Solvable)
            {
                sb.Append($"Solvable. {ArrowCount} arrows, min {MinTaps} taps, {Layers} layers ");
                sb.Append($"({string.Join(",", LayerSizes)}), {FreeAtStart} free at start, ");
                sb.Append($"avg {AverageFreePerLayer:0.0} free per layer.");
            }
            else
            {
                sb.Append($"NOT solvable. Stuck after removing {SolutionOrder.Count}/{ArrowCount} arrows. ");
                sb.Append($"Stuck arrows (index in file): {string.Join(", ", StuckArrows)}.");
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Checks whether a level can be cleared, and measures how hard it is.
    ///
    /// Greedy is enough here: removing an arrow only frees cells and can never block another arrow,
    /// so "keep removing anything that's free" clears the grid if and only if the level is solvable.
    /// Removing all free arrows at once per round also gives the number of layers (chain depth).
    /// </summary>
    public static class LevelSolver
    {
        /// <summary>Solves a level file. Invalid arrows are skipped and described in <paramref name="errors"/>.</summary>
        public static SolveReport Solve(LevelData data, List<string> errors = null)
        {
            var model = new GridModel(data.width, data.height);
            var idToIndex = new List<int>(); // model ids are handed out 0,1,2.. in the order arrows are added
            for (int i = 0; i < data.arrows.Length; i++)
            {
                if (LevelLoader.TryAddEntry(model, data.arrows[i], out string error)) idToIndex.Add(i);
                else errors?.Add($"arrow #{i}: {error}");
            }
            return Run(model, idToIndex, data.arrows.Length);
        }

        /// <summary>Solves a copy of a live model (the model itself is not changed). Indices are arrow ids.</summary>
        public static SolveReport Solve(GridModel source)
        {
            var copy = new GridModel(source.Width, source.Height);
            var idToSourceId = new List<int>();
            int maxId = 0;
            foreach (var a in source.Arrows)
            {
                copy.TryAddArrow(a.Direction, a.Cells, out _, out _);
                idToSourceId.Add(a.Id);
                if (a.Id > maxId) maxId = a.Id;
            }
            return Run(copy, idToSourceId, maxId + 1);
        }

        private static SolveReport Run(GridModel model, List<int> idToIndex, int indexCount)
        {
            var report = new SolveReport { ArrowCount = model.ArrowCount, LayerOfArrow = new int[indexCount] };
            for (int i = 0; i < indexCount; i++) report.LayerOfArrow[i] = -1;

            var free = new List<Arrow>();
            while (model.ArrowCount > 0)
            {
                free.Clear();
                foreach (var arrow in model.Arrows)
                    if (model.CheckMove(arrow).Outcome == MoveOutcome.Escaped) free.Add(arrow);
                if (free.Count == 0) break; // stuck: arrows are blocking each other in a loop

                if (report.Layers == 0) report.FreeAtStart = free.Count;
                report.LayerSizes.Add(free.Count);

                foreach (var arrow in free)
                {
                    int index = idToIndex[arrow.Id];
                    report.SolutionOrder.Add(index);
                    report.LayerOfArrow[index] = report.Layers;
                    model.RemoveArrow(arrow.Id);
                }
                report.Layers++;
            }

            report.Solvable = model.ArrowCount == 0;
            foreach (var arrow in model.Arrows) report.StuckArrows.Add(idToIndex[arrow.Id]);
            return report;
        }
    }
}
