using System;

namespace ArrowEscape.Level
{
    /// <summary>
    /// The JSON shape of one level file. Plain fields so Unity's JsonUtility can read it.
    ///
    /// Example:
    /// {
    ///   "width": 4, "height": 4,
    ///   "arrowColor": "#7A5CFF",      (optional: one color for every arrow)
    ///   "arrows": [
    ///     { "dir": "Right", "cells": [0,0] },
    ///     { "dir": "Up",    "cells": [3,1, 3,0] }
    ///   ]
    /// }
    /// </summary>
    [Serializable]
    public class LevelData
    {
        /// <summary>Not stored in the file: levels are just numbered. The loader fills in the file name for logs.</summary>
        [NonSerialized] public string name;
        public int width;
        public int height;

        // No "lives" here: every level gets the same number of lives, set on LevelBootstrap.
        // Old files that still have a "lives" entry load fine; JsonUtility ignores it.

        /// <summary>
        /// Leave it out (or empty) for multicolour: every arrow gets its own color.
        /// Set it to an HTML color like "#7A5CFF" to draw every arrow in that one color.
        /// </summary>
        public string arrowColor;

        /// <summary>True and the color when the level uses one color for all arrows.</summary>
        public bool TryGetArrowColor(out UnityEngine.Color color)
        {
            color = UnityEngine.Color.white;
            return !string.IsNullOrWhiteSpace(arrowColor) && UnityEngine.ColorUtility.TryParseHtmlString(arrowColor.Trim(), out color);
        }

        public ArrowEntry[] arrows;
    }

    [Serializable]
    public class ArrowEntry
    {
        /// <summary>"Up", "Down", "Left" or "Right" (case doesn't matter).</summary>
        public string dir;

        /// <summary>
        /// Flat list of x,y pairs: head first, then body, then tail.
        /// [3,1, 3,0] means head at (3,1), tail at (3,0). (0,0) is the bottom-left cell.
        /// JsonUtility can't read nested arrays, which is why this list is flat.
        /// </summary>
        public int[] cells;
    }
}
