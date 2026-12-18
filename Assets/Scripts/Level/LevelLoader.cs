using System;
using System.Collections.Generic;
using System.Linq;
using ArrowEscape.Core;
using UnityEngine;

namespace ArrowEscape.Level
{
    /// <summary>
    /// Finds level files and turns them into a GridModel.
    /// Every .json file in Assets/Resources/Levels/ is a level, ordered by file name,
    /// so adding Level_06.json adds a level without touching code.
    /// </summary>
    public static class LevelLoader
    {
        public const string LevelsFolder = "Levels"; // relative to any Resources folder

        public static List<TextAsset> LoadAllLevelFiles()
        {
            return Resources.LoadAll<TextAsset>(LevelsFolder)
                .OrderBy(t => t.name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static LevelData Parse(TextAsset file)
        {
            var data = JsonUtility.FromJson<LevelData>(file.text);
            if (data == null) throw new FormatException($"Level '{file.name}' is not valid JSON");
            if (string.IsNullOrEmpty(data.name)) data.name = file.name;
            data.arrows ??= Array.Empty<ArrowEntry>();
            return data;
        }

        /// <summary>
        /// Builds the grid and places every arrow it can. Arrows that fail validation are
        /// skipped and described in <paramref name="errors"/>, so one typo doesn't kill the level.
        /// </summary>
        public static GridModel BuildModel(LevelData data, List<string> errors)
        {
            var model = new GridModel(data.width, data.height);
            for (int i = 0; i < data.arrows.Length; i++)
            {
                if (!TryAddEntry(model, data.arrows[i], out string error))
                    errors.Add($"[{data.name}] arrow #{i}: {error}");
            }
            return model;
        }

        public static bool TryAddEntry(GridModel model, ArrowEntry entry, out string error)
        {
            if (entry == null) { error = "entry is null"; return false; }

            if (!Enum.TryParse(entry.dir, true, out Direction direction) || !Enum.IsDefined(typeof(Direction), direction))
            {
                error = $"unknown direction '{entry.dir}' (use Up, Down, Left or Right)";
                return false;
            }

            if (entry.cells == null || entry.cells.Length == 0 || entry.cells.Length % 2 != 0)
            {
                error = "cells must be a non-empty list of x,y pairs";
                return false;
            }

            var cells = new List<Vector2Int>(entry.cells.Length / 2);
            for (int i = 0; i < entry.cells.Length; i += 2)
                cells.Add(new Vector2Int(entry.cells[i], entry.cells[i + 1]));

            return model.TryAddArrow(direction, cells, out _, out error);
        }
    }
}
