using System;
using System.Collections.Generic;
using ArrowEscape.Core;
using UnityEngine;

namespace ArrowEscape.Level
{
    [Serializable]
    public class GeneratorSettings
    {
        public int width = 6;
        public int height = 6;
        [Tooltip("Share of cells covered by arrows. 1 = full grid.")]
        public float fill = 1f;
        public int minLength = 2;
        public int maxLength = 5;
        [Tooltip("Chance an arrow turns while growing. Higher = more bends.")]
        public float bendChance = 0.35f;
        [Tooltip("Chance the head keeps going the way the body runs (instead of pointing sideways).")]
        public float straightHeadChance = 0.6f;

        [Header("Difficulty targets")]
        public int minLayers = 1;
        public int maxLayers = 99;
        public int maxFreeAtStart = 99;

        [Header("Search")]
        [Tooltip("0 = random every time. Set a number to get the same level again.")]
        public int seed;
        public int attempts = 300;
    }

    public sealed class GeneratedLevel
    {
        public LevelData Data;
        public SolveReport Report;
        public int Seed;           // put this in settings.seed to get exactly this level again
        public bool MeetsTargets;
    }

    /// <summary>
    /// Makes solvable levels in three steps, repeated until the difficulty targets are met:
    ///   1. Fill: cover the grid with random snake-shaped paths.
    ///   2. Heads: pick which end of each path is the head, and a direction for it.
    ///   3. Repair: run the solver; while it's stuck, re-point one stuck arrow toward a clearer exit.
    /// Pure C#: the editor window calls it, and it could run in a test or at runtime too.
    /// </summary>
    public static class LevelGenerator
    {
        private static readonly Direction[] AllDirections = { Direction.Up, Direction.Down, Direction.Left, Direction.Right };

        private sealed class Piece
        {
            public List<Vector2Int> Path;   // as grown; either end can become the head
            public List<Vector2Int> Cells;  // head first
            public Direction Dir;
        }

        public static GeneratedLevel Generate(GeneratorSettings s, out string message)
        {
            int w = Mathf.Clamp(s.width, 2, 30), h = Mathf.Clamp(s.height, 2, 30);
            int minLen = Mathf.Max(1, s.minLength), maxLen = Mathf.Max(minLen, s.maxLength);
            int baseSeed = s.seed != 0 ? s.seed : new System.Random().Next(1, int.MaxValue);

            GeneratedLevel best = null;
            int bestPenalty = int.MaxValue;

            for (int attempt = 0; attempt < Mathf.Max(1, s.attempts); attempt++)
            {
                int seed = unchecked(baseSeed + attempt * 7919);
                var rng = new System.Random(seed);

                var owner = new int[w, h];
                var paths = Fill(w, h, s.fill, minLen, maxLen, s.bendChance, rng, owner);
                if (paths.Count == 0) continue;

                var pieces = new List<Piece>(paths.Count);
                foreach (var path in paths) pieces.Add(PickHead(path, s.straightHeadChance, rng));

                var report = Repair(pieces, owner, w, h, s, rng);
                if (report == null) continue; // couldn't make this layout solvable; try a new one

                int penalty = Penalty(report, s);
                if (penalty < bestPenalty)
                {
                    bestPenalty = penalty;
                    best = new GeneratedLevel { Data = ToData(pieces, w, h, s), Report = report, Seed = seed, MeetsTargets = penalty == 0 };
                }
                if (penalty == 0) break;
            }

            if (best == null)
                message = "Couldn't make a solvable level with these settings. Try lower fill or shorter arrows.";
            else if (best.MeetsTargets)
                message = $"Done (seed {best.Seed}).";
            else
                message = $"Closest found (seed {best.Seed}), but it misses the difficulty targets. " +
                          "Loosen the targets, change the grid size, or raise attempts.";
            return best;
        }

        // ------------------------------------------------------------------ 1. fill

        private static List<List<Vector2Int>> Fill(int w, int h, float fill, int minLen, int maxLen, float bendChance,
                                                    System.Random rng, int[,] owner)
        {
            for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
                owner[x, y] = -1;

            var starts = new List<Vector2Int>(w * h);
            for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
                starts.Add(new Vector2Int(x, y));
            Shuffle(starts, rng);

            int target = Mathf.CeilToInt(Mathf.Clamp01(fill) * w * h);
            int filled = 0;
            var paths = new List<List<Vector2Int>>();
            var options = new List<Vector2Int>(4);

            foreach (var start in starts)
            {
                if (filled >= target) break;
                if (owner[start.x, start.y] != -1) continue;

                int id = paths.Count;
                var path = new List<Vector2Int> { start };
                owner[start.x, start.y] = id;

                int length = rng.Next(minLen, maxLen + 1);
                var dir = AllDirections[rng.Next(4)].ToOffset();
                while (path.Count < length)
                {
                    var last = path[path.Count - 1];
                    options.Clear();
                    foreach (var d in AllDirections)
                    {
                        var n = last + d.ToOffset();
                        if (IsFree(n, w, h, owner)) options.Add(d.ToOffset());
                    }
                    if (options.Count == 0) break;

                    bool canGoStraight = options.Contains(dir);
                    if (!canGoStraight || rng.NextDouble() < bendChance) dir = options[rng.Next(options.Count)];

                    var next = last + dir;
                    path.Add(next);
                    owner[next.x, next.y] = id;
                }

                // A lonely 1-cell piece when arrows should be longer: glue it onto a neighbour's end if possible.
                if (path.Count == 1 && minLen > 1 && TryJoinNeighbour(start, paths, owner, maxLen, w, h))
                {
                    filled++;
                    continue;
                }

                paths.Add(path);
                filled += path.Count;
            }
            return paths;
        }

        private static bool TryJoinNeighbour(Vector2Int cell, List<List<Vector2Int>> paths, int[,] owner, int maxLen, int w, int h)
        {
            foreach (var d in AllDirections)
            {
                var n = cell + d.ToOffset();
                if (n.x < 0 || n.y < 0 || n.x >= w || n.y >= h) continue;
                int other = owner[n.x, n.y];
                if (other < 0 || other >= paths.Count) continue;

                var p = paths[other];
                if (p.Count >= maxLen) continue;
                if (p[p.Count - 1] == n) { p.Add(cell); owner[cell.x, cell.y] = other; return true; }
                if (p[0] == n) { p.Insert(0, cell); owner[cell.x, cell.y] = other; return true; }
            }
            return false;
        }

        private static bool IsFree(Vector2Int p, int w, int h, int[,] owner) =>
            p.x >= 0 && p.y >= 0 && p.x < w && p.y < h && owner[p.x, p.y] == -1;

        // ------------------------------------------------------------------ 2. heads

        /// <summary>
        /// All valid (head end, direction) choices for a path. A 1-cell arrow may point any way; a longer one
        /// must point the way its body runs into the head (never turned sideways at the end), so only the
        /// choice of WHICH end is the head remains: at most 2 options.
        /// </summary>
        private static List<Piece> Options(List<Vector2Int> path)
        {
            var list = new List<Piece>();
            if (path.Count == 1)
            {
                foreach (var d in AllDirections)
                    list.Add(new Piece { Path = path, Cells = new List<Vector2Int>(path), Dir = d });
                return list;
            }
            for (int end = 0; end < 2; end++)
            {
                var cells = new List<Vector2Int>(path);
                if (end == 1) cells.Reverse();
                var step = cells[0] - cells[1];
                foreach (var d in AllDirections)
                    if (d.ToOffset() == step) list.Add(new Piece { Path = path, Cells = cells, Dir = d });
            }
            return list;
        }

        private static Piece PickHead(List<Vector2Int> path, float straightChance, System.Random rng)
        {
            var options = Options(path);
            if (path.Count > 1 && rng.NextDouble() < straightChance)
            {
                // Prefer the head continuing the line of the body: reads naturally, like the original genre.
                var straight = options.FindAll(o => o.Cells[0] - o.Cells[1] == o.Dir.ToOffset());
                if (straight.Count > 0) return straight[rng.Next(straight.Count)];
            }
            return options[rng.Next(options.Count)];
        }

        // ------------------------------------------------------------------ 3. repair

        private static SolveReport Repair(List<Piece> pieces, int[,] owner, int w, int h, GeneratorSettings s, System.Random rng)
        {
            int maxIterations = pieces.Count * 6 + 20;
            for (int i = 0; i < maxIterations; i++)
            {
                var report = LevelSolver.Solve(ToData(pieces, w, h, s));
                if (report.Solvable) return report;

                // Re-point one stuck arrow. Usually pick the option with the fewest other arrows in its way;
                // sometimes pick at random so we don't get stuck flipping the same arrows back and forth.
                int index = report.StuckArrows[rng.Next(report.StuckArrows.Count)];
                var options = Options(pieces[index].Path);
                Piece choice;
                if (rng.NextDouble() < 0.25)
                {
                    choice = options[rng.Next(options.Count)];
                }
                else
                {
                    int bestScore = int.MaxValue;
                    var bestOptions = new List<Piece>();
                    foreach (var o in options)
                    {
                        int score = CountBlockersAhead(o, index, owner, w, h);
                        if (score < bestScore) { bestScore = score; bestOptions.Clear(); }
                        if (score == bestScore) bestOptions.Add(o);
                    }
                    choice = bestOptions[rng.Next(bestOptions.Count)];
                }
                pieces[index] = choice;
            }
            return null;
        }

        private static int CountBlockersAhead(Piece piece, int selfIndex, int[,] owner, int w, int h)
        {
            var step = piece.Dir.ToOffset();
            var p = piece.Cells[0] + step;
            int count = 0;
            while (p.x >= 0 && p.y >= 0 && p.x < w && p.y < h)
            {
                int o = owner[p.x, p.y];
                if (o != -1 && o != selfIndex) count++;
                p += step;
            }
            return count;
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>0 = meets every target; higher = further away.</summary>
        private static int Penalty(SolveReport r, GeneratorSettings s)
        {
            int p = 0;
            if (r.Layers < s.minLayers) p += s.minLayers - r.Layers;
            if (r.Layers > s.maxLayers) p += r.Layers - s.maxLayers;
            if (r.FreeAtStart > s.maxFreeAtStart) p += r.FreeAtStart - s.maxFreeAtStart;
            return p;
        }

        private static LevelData ToData(List<Piece> pieces, int w, int h, GeneratorSettings s)
        {
            var data = new LevelData
            {
                width = w,
                height = h,
                arrows = new ArrowEntry[pieces.Count]
            };
            for (int i = 0; i < pieces.Count; i++)
            {
                var cells = pieces[i].Cells;
                var flat = new int[cells.Count * 2];
                for (int k = 0; k < cells.Count; k++)
                {
                    flat[k * 2] = cells[k].x;
                    flat[k * 2 + 1] = cells[k].y;
                }
                data.arrows[i] = new ArrowEntry { dir = pieces[i].Dir.ToString(), cells = flat };
            }
            return data;
        }

        private static void Shuffle<T>(List<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
