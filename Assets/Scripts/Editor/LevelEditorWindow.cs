using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using ArrowEscape.Level;
using UnityEditor;
using UnityEngine;

namespace ArrowEscape.EditorTools
{
    /// <summary>
    /// Tools > Arrow Escape > Level Editor
    /// One window for making levels:
    ///   - Draw arrows by hand on the grid (the solver re-checks after every change)
    ///   - Or generate one, then touch it up by hand
    ///   - Load / save Level_NN.json files, and check every level file at once
    ///
    /// Mouse on the grid:
    ///   drag from an empty cell     draw an arrow from tail to head; it points the way you dragged
    ///   click an arrow              turn its head to the next direction
    ///   shift + click an arrow      swap head and tail
    ///   right-click an arrow        delete it
    /// </summary>
    public class LevelEditorWindow : EditorWindow
    {
        private const string LevelsFolder = "Assets/Resources/Levels";
        private const int MinSize = 2, MaxSize = 15, MaxUndo = 100;

        private static readonly string[] Directions = { "Up", "Right", "Down", "Left" };
        private static readonly Vector2Int[] Offsets = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        // Serialized so the level you're editing survives script recompiles.
        [SerializeField] private LevelData level;
        [SerializeField] private GeneratorSettings settings = new GeneratorSettings();
        [SerializeField] private int saveNumber = 1;
        [SerializeField] private int loadIndex;
        [SerializeField] private bool showLayers = true;
        [SerializeField] private bool showGenerator;
        [SerializeField] private bool showCheckAll;
        [SerializeField] private Color lastSingleColor = new Color(0.55f, 0.42f, 0.94f); // used when "Same color" is switched on

        private SolveReport _report;
        private string _issues;
        private string _message;
        private MessageType _messageType;
        private readonly List<string> _undo = new List<string>();

        private List<Vector2Int> _drawing; // arrow being dragged, tail first
        private Rect _gridRect;
        private float _cell;

        private List<TextAsset> _files = new List<TextAsset>();
        private string[] _fileNames = new string[0];
        private readonly List<(string file, LevelData data, SolveReport report, string errors)> _checked =
            new List<(string, LevelData, SolveReport, string)>();

        private Vector2 _scroll;
        private GUIStyle _cellLabel;

        [MenuItem("Tools/Arrow Escape/Level Editor")]
        private static void Open() => GetWindow<LevelEditorWindow>("Level Editor");

        private void OnEnable()
        {
            if (level == null || level.width <= 0) NewEmpty(5, 5);
            RefreshFiles();
            Resolve();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            DrawFileBar();
            EditorGUILayout.Space();
            DrawLevelFields();
            EditorGUILayout.Space();
            DrawGridEditor();
            DrawResult();
            EditorGUILayout.Space();
            DrawSave();

            EditorGUILayout.Space(10);
            showGenerator = EditorGUILayout.Foldout(showGenerator, "Generator", true, EditorStyles.foldoutHeader);
            if (showGenerator) DrawGenerator();

            EditorGUILayout.Space(6);
            showCheckAll = EditorGUILayout.Foldout(showCheckAll, "Check all level files", true, EditorStyles.foldoutHeader);
            if (showCheckAll) DrawCheckAll();

            EditorGUILayout.EndScrollView();
        }

        // ================================================================== file bar

        private void DrawFileBar()
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("New", GUILayout.Width(60)))
            {
                PushUndo();
                NewEmpty(level.width, level.height);
                saveNumber = NextLevelNumber();
                Resolve();
            }

            if (_fileNames.Length > 0)
            {
                loadIndex = Mathf.Clamp(loadIndex, 0, _fileNames.Length - 1);
                loadIndex = EditorGUILayout.Popup(loadIndex, _fileNames);
                if (GUILayout.Button("Load", GUILayout.Width(60))) LoadFile(_files[loadIndex]);
            }
            else
            {
                EditorGUILayout.LabelField("No level files yet");
            }
            if (GUILayout.Button("↻", GUILayout.Width(26))) RefreshFiles();

            GUI.enabled = _undo.Count > 0;
            if (GUILayout.Button($"Undo ({_undo.Count})", GUILayout.Width(80))) Undo();
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
        }

        private void DrawLevelFields()
        {
            EditorGUILayout.BeginHorizontal();
            int w = Mathf.Clamp(EditorGUILayout.DelayedIntField("Width", level.width), MinSize, MaxSize);
            int h = Mathf.Clamp(EditorGUILayout.DelayedIntField("Height", level.height), MinSize, MaxSize);
            EditorGUILayout.EndHorizontal();
            if (w != level.width || h != level.height) Change(() => Resize(w, h));

            DrawColorField();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Clear arrows")) Change(() => level.arrows = new ArrowEntry[0]);
            showLayers = GUILayout.Toggle(showLayers, new GUIContent(" Show layer numbers",
                "Number on each head = the round it can first be removed in (1 = free at start)."));
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>"Same color for all arrows" toggle + color picker. Off = multicolour (the field is left out of the file).</summary>
        private void DrawColorField()
        {
            bool single = level.TryGetArrowColor(out var current);

            EditorGUILayout.BeginHorizontal();
            bool wantSingle = EditorGUILayout.ToggleLeft(
                new GUIContent("Same color for all arrows", "Off = every arrow gets its own color. On = all arrows use the color on the right."),
                single, GUILayout.Width(190));

            EditorGUI.BeginDisabledGroup(!wantSingle);
            EditorGUI.BeginChangeCheck();
            var picked = EditorGUILayout.ColorField(GUIContent.none, single ? current : lastSingleColor, true, false, false);
            bool colorChanged = EditorGUI.EndChangeCheck();
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();

            if (wantSingle != single)
            {
                Change(() => level.arrowColor = wantSingle ? ToHex(lastSingleColor) : null);
            }
            else if (wantSingle && colorChanged)
            {
                // No undo step per color: dragging the picker would fill the undo list.
                lastSingleColor = picked;
                level.arrowColor = ToHex(picked);
                Repaint();
            }
        }

        private static string ToHex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        // ================================================================== grid editor

        private void DrawGridEditor()
        {
            EditorGUILayout.HelpBox(
                "Drag from an empty cell to draw an arrow (tail → head).  Click a 1-cell arrow: turn it.  " +
                "Shift+click: swap head/tail.  Right-click: delete.\n" +
                "Longer arrows always point the way their body runs (the head can't be turned sideways).", MessageType.None);

            float maxSize = Mathf.Min(position.width - 30f, 520f);
            _cell = Mathf.Floor(maxSize / Mathf.Max(level.width, level.height));
            _gridRect = GUILayoutUtility.GetRect(_cell * level.width, _cell * level.height, GUILayout.ExpandWidth(false));
            _gridRect.width = _cell * level.width;
            _gridRect.height = _cell * level.height;

            HandleMouse(Event.current);
            if (Event.current.type == EventType.Repaint) DrawGrid();
        }

        private void HandleMouse(Event e)
        {
            bool inside = _gridRect.Contains(e.mousePosition);
            var cell = MouseToCell(e.mousePosition);

            switch (e.type)
            {
                case EventType.MouseDown when inside && e.button == 0:
                {
                    int hit = ArrowAt(cell);
                    if (hit >= 0)
                    {
                        if (e.shift) Change(() => Flip(hit));
                        else Change(() => Rotate(hit));
                    }
                    else
                    {
                        _drawing = new List<Vector2Int> { cell };
                    }
                    e.Use();
                    break;
                }
                case EventType.MouseDown when inside && e.button == 1:
                {
                    int hit = ArrowAt(cell);
                    if (hit >= 0) Change(() => RemoveArrow(hit));
                    e.Use();
                    break;
                }
                case EventType.MouseDrag when _drawing != null:
                    ExtendDrawing(cell);
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseUp when _drawing != null && e.button == 0:
                    var path = _drawing;
                    _drawing = null;
                    Change(() => AddDrawnArrow(path));
                    e.Use();
                    break;
            }
        }

        /// <summary>Walks one cell at a time toward the mouse, so fast drags don't skip cells.</summary>
        private void ExtendDrawing(Vector2Int target)
        {
            target.x = Mathf.Clamp(target.x, 0, level.width - 1);
            target.y = Mathf.Clamp(target.y, 0, level.height - 1);

            for (int guard = 0; guard < 64 && _drawing[_drawing.Count - 1] != target; guard++)
            {
                var last = _drawing[_drawing.Count - 1];
                var step = last.x != target.x
                    ? new Vector2Int(Math.Sign(target.x - last.x), 0)
                    : new Vector2Int(0, Math.Sign(target.y - last.y));
                var next = last + step;

                if (_drawing.Count >= 2 && next == _drawing[_drawing.Count - 2])
                    _drawing.RemoveAt(_drawing.Count - 1);          // dragged back: undo the last cell
                else if (ArrowAt(next) < 0 && !_drawing.Contains(next))
                    _drawing.Add(next);
                else
                    break;                                          // blocked by another arrow or itself
            }
        }

        private void AddDrawnArrow(List<Vector2Int> tailFirst)
        {
            var cells = new List<Vector2Int>(tailFirst);
            cells.Reverse(); // the cell where you let go is the head

            string dir = cells.Count > 1 ? DirOf(cells[0] - cells[1]) : "Up";
            var list = new List<ArrowEntry>(level.arrows) { new ArrowEntry { dir = dir, cells = Flatten(cells) } };
            level.arrows = list.ToArray();
        }

        /// <summary>Turn a 1-cell arrow clockwise. Longer arrows are locked to their body (see LockDirections).</summary>
        private void Rotate(int index)
        {
            var a = level.arrows[index];
            if (a.cells.Length >= 4)
            {
                ShowMessage("Locked: an arrow's head always points the way its body runs. " +
                            "Shift+click to swap head and tail, or redraw it.", MessageType.Info);
                return;
            }
            int current = Array.IndexOf(Directions, Normalize(a.dir));
            for (int i = 1; i <= 4; i++)
            {
                int d = (Math.Max(current, 0) + i) % 4;
                if (a.cells.Length >= 4 && CellOf(a, 0) + Offsets[d] == CellOf(a, 1)) continue;
                a.dir = Directions[d];
                return;
            }
        }

        /// <summary>Swap head and tail; the new head points the way the body runs.</summary>
        private void Flip(int index)
        {
            var a = level.arrows[index];
            int n = a.cells.Length / 2;
            if (n < 2) { Rotate(index); return; }

            var cells = new List<Vector2Int>(n);
            for (int k = n - 1; k >= 0; k--) cells.Add(CellOf(a, k));
            a.cells = Flatten(cells);
            a.dir = DirOf(cells[0] - cells[1]);
        }

        private void RemoveArrow(int index)
        {
            var list = new List<ArrowEntry>(level.arrows);
            list.RemoveAt(index);
            level.arrows = list.ToArray();
        }

        private void Resize(int w, int h)
        {
            int before = level.arrows.Length;
            var kept = new List<ArrowEntry>();
            foreach (var a in level.arrows)
            {
                bool fits = true;
                for (int k = 0; k < a.cells.Length; k += 2)
                    if (a.cells[k] >= w || a.cells[k + 1] >= h) { fits = false; break; }
                if (fits) kept.Add(a);
            }
            level.width = w;
            level.height = h;
            level.arrows = kept.ToArray();
            if (kept.Count < before) ShowMessage($"Resized: removed {before - kept.Count} arrow(s) that no longer fit.", MessageType.Warning);
        }

        // ================================================================== drawing

        private void DrawGrid()
        {
            EditorGUI.DrawRect(_gridRect, new Color(0.12f, 0.12f, 0.14f));
            for (int x = 0; x < level.width; x++)
            for (int y = 0; y < level.height; y++)
                EditorGUI.DrawRect(Shrink(CellRect(x, y), 2f), new Color(0.2f, 0.21f, 0.25f));

            _cellLabel ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.black } };
            _cellLabel.fontSize = Mathf.Clamp((int)(_cell * 0.35f), 8, 20);
            bool single = level.TryGetArrowColor(out var levelColor);

            for (int i = 0; i < level.arrows.Length; i++)
            {
                var a = level.arrows[i];
                if (a?.cells == null || a.cells.Length < 2) continue;

                bool stuck = _report != null && _report.StuckArrows.Contains(i);
                var color = stuck ? new Color(0.9f, 0.25f, 0.25f) : single ? levelColor : ColorFor(i);
                var body = color * 0.8f;
                body.a = 1f;

                var cells = new List<Vector2Int>();
                for (int k = 0; k < a.cells.Length / 2; k++) cells.Add(CellOf(a, k));
                DrawPath(cells, body);

                var head = CellRect(cells[0].x, cells[0].y);
                EditorGUI.DrawRect(Shrink(head, _cell * 0.12f), color);

                string label = Glyph(a.dir);
                if (showLayers && _report != null && i < _report.LayerOfArrow.Length && _report.LayerOfArrow[i] >= 0)
                    label += (_report.LayerOfArrow[i] + 1).ToString();
                if (stuck) label += "✕";
                GUI.Label(head, label, _cellLabel);
            }

            if (_drawing != null)
            {
                DrawPath(_drawing, new Color(1f, 1f, 1f, 0.8f));
                var tip = _drawing[_drawing.Count - 1];
                EditorGUI.DrawRect(Shrink(CellRect(tip.x, tip.y), _cell * 0.18f), Color.white);
            }
        }

        /// <summary>Draws body cells (skipping the first one) plus links between neighbours.</summary>
        private void DrawPath(List<Vector2Int> cells, Color color)
        {
            for (int k = 1; k < cells.Count; k++)
            {
                Rect r1 = CellRect(cells[k - 1].x, cells[k - 1].y), r2 = CellRect(cells[k].x, cells[k].y);
                EditorGUI.DrawRect(Shrink(Rect.MinMaxRect(Mathf.Min(r1.xMin, r2.xMin), Mathf.Min(r1.yMin, r2.yMin),
                                                          Mathf.Max(r1.xMax, r2.xMax), Mathf.Max(r1.yMax, r2.yMax)), _cell * 0.33f), color);
                EditorGUI.DrawRect(Shrink(r2, _cell * 0.3f), color);
            }
        }

        private void DrawResult()
        {
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _messageType);
            if (!string.IsNullOrEmpty(_issues)) EditorGUILayout.HelpBox("Invalid arrows (ignored by the game):\n" + _issues, MessageType.Error);
            if (_report == null) return;

            if (level.arrows.Length == 0)
                EditorGUILayout.HelpBox("Empty level. Drag on the grid to draw arrows.", MessageType.Info);
            else
                EditorGUILayout.HelpBox(_report.Summary(), _report.Solvable ? MessageType.Info : MessageType.Error);
        }

        // ================================================================== save / load

        private void DrawSave()
        {
            EditorGUILayout.BeginHorizontal();
            saveNumber = Mathf.Max(1, EditorGUILayout.IntField("Save as Level_", saveNumber));
            if (GUILayout.Button("Save", GUILayout.Width(80), GUILayout.Height(20))) Save();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField($"→ {LevelsFolder}/{FileName(saveNumber)}", EditorStyles.miniLabel);
        }

        private void Save()
        {
            if (level.arrows.Length == 0) { ShowMessage("Nothing to save: the level has no arrows.", MessageType.Warning); return; }
            if (_report != null && !_report.Solvable &&
                !EditorUtility.DisplayDialog("Level is not solvable", "The solver got stuck on this level. Save anyway?", "Save anyway", "Cancel"))
                return;

            string fileName = FileName(saveNumber);
            string assetPath = $"{LevelsFolder}/{fileName}";
            string fullPath = Path.Combine(Application.dataPath, "Resources", "Levels", fileName);
            if (File.Exists(fullPath) &&
                !EditorUtility.DisplayDialog("Replace level?", $"{assetPath} already exists. Replace it?", "Replace", "Cancel"))
                return;

            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllText(fullPath, LevelJsonWriter.ToJson(level));
            AssetDatabase.ImportAsset(assetPath);
            RefreshFiles();
            ShowMessage($"Saved {assetPath}.", MessageType.Info);
            Debug.Log($"Saved {assetPath}: {_report?.Summary()}");
            if (level.TryGetArrowColor(out var c)) lastSingleColor = c;
        }

        private void LoadFile(TextAsset file)
        {
            try
            {
                var data = LevelLoader.Parse(file);
                PushUndo();
                level = data;
                var m = Regex.Match(file.name, @"^Level_(\d+)$");
                if (m.Success) saveNumber = int.Parse(m.Groups[1].Value);
                ShowMessage($"Loaded {file.name}.", MessageType.Info);
                Resolve(); // after the message, so a "fixed N arrows" warning isn't hidden
            }
            catch (Exception e)
            {
                ShowMessage($"Couldn't load {file.name}: {e.Message}", MessageType.Error);
            }
        }

        private void RefreshFiles()
        {
            _files = LevelLoader.LoadAllLevelFiles();
            _fileNames = _files.ConvertAll(f => f.name).ToArray();
        }

        private static string FileName(int number) => $"Level_{number:00}.json";

        private static int NextLevelNumber()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Levels");
            if (!Directory.Exists(dir)) return 1;
            int max = 0;
            foreach (var file in Directory.GetFiles(dir, "Level_*.json"))
            {
                var m = Regex.Match(Path.GetFileName(file), @"^Level_(\d+)\.json$");
                if (m.Success) max = Mathf.Max(max, int.Parse(m.Groups[1].Value));
            }
            return max + 1;
        }

        // ================================================================== generator

        private void DrawGenerator()
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.LabelField("Presets (starting points for levels 1-5)", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            for (int i = 1; i <= 5; i++)
                if (GUILayout.Button($"Level {i}")) ApplyPreset(i);
            EditorGUILayout.EndHorizontal();

            var s = settings;
            s.width = EditorGUILayout.IntSlider("Width", s.width, MinSize, MaxSize);
            s.height = EditorGUILayout.IntSlider("Height", s.height, MinSize, MaxSize);
            s.fill = EditorGUILayout.Slider(new GUIContent("Fill", "1 = every cell has an arrow"), s.fill, 0.2f, 1f);
            s.minLength = EditorGUILayout.IntSlider("Min arrow length", s.minLength, 1, 10);
            s.maxLength = EditorGUILayout.IntSlider("Max arrow length", Mathf.Max(s.maxLength, s.minLength), s.minLength, 15);
            s.bendChance = EditorGUILayout.Slider(new GUIContent("Bend chance", "Higher = more turns in each arrow"), s.bendChance, 0f, 1f);
            s.straightHeadChance = EditorGUILayout.Slider(new GUIContent("Straight head chance", "Chance the head points the way the body runs"), s.straightHeadChance, 0f, 1f);
            s.minLayers = EditorGUILayout.IntField(new GUIContent("Min layers", "Rounds of removal needed. More = longer chains."), s.minLayers);
            s.maxLayers = EditorGUILayout.IntField("Max layers", Mathf.Max(s.maxLayers, s.minLayers));
            s.maxFreeAtStart = EditorGUILayout.IntField(new GUIContent("Max free at start", "Arrows tappable at the start. Fewer = harder."), s.maxFreeAtStart);
            s.seed = EditorGUILayout.IntField(new GUIContent("Seed", "0 = random. Reuse a seed to get the same level again."), s.seed);
            s.attempts = EditorGUILayout.IntSlider("Attempts", s.attempts, 1, 2000);

            if (GUILayout.Button("Generate into editor (replaces current level)", GUILayout.Height(26))) Generate();
            EditorGUI.indentLevel--;
        }

        private void ApplyPreset(int n)
        {
            var s = settings;
            switch (n)
            {
                case 1: SetPreset(s, 4, 4, 0.5f, 1, 2, 0.0f, 1, 2, 99); break;
                case 2: SetPreset(s, 5, 5, 0.8f, 2, 3, 0.2f, 2, 3, 99); break;
                case 3: SetPreset(s, 6, 6, 1.0f, 2, 4, 0.3f, 3, 5, 4); break;
                case 4: SetPreset(s, 7, 7, 1.0f, 2, 5, 0.4f, 4, 7, 3); break;
                default: SetPreset(s, 8, 8, 1.0f, 3, 7, 0.5f, 6, 12, 2); break;
            }
            saveNumber = n;
            GUI.FocusControl(null);
        }

        private static void SetPreset(GeneratorSettings s, int w, int h, float fill, int minLen, int maxLen, float bend,
                                      int minLayers, int maxLayers, int maxFree)
        {
            s.width = w; s.height = h; s.fill = fill;
            s.minLength = minLen; s.maxLength = maxLen; s.bendChance = bend;
            s.minLayers = minLayers; s.maxLayers = maxLayers; s.maxFreeAtStart = maxFree;
            s.seed = 0;
        }

        private void Generate()
        {
            var result = LevelGenerator.Generate(settings, out string message);
            if (result == null) { ShowMessage(message, MessageType.Error); return; }

            PushUndo();
            string keepColor = level.arrowColor; // the generator only makes arrows; keep the color choice
            level = result.Data;
            level.arrowColor = keepColor;
            Resolve();
            ShowMessage(message + " Edit it by hand if you like, then Save.", result.MeetsTargets ? MessageType.Info : MessageType.Warning);
        }

        // ================================================================== check all

        private void DrawCheckAll()
        {
            if (GUILayout.Button("Check all level files (solvable? how hard?)")) CheckAll();
            foreach (var row in _checked)
            {
                EditorGUILayout.BeginHorizontal();
                string label = row.report == null ? $"{row.file}: {row.errors}"
                    : $"{row.file}: {(row.report.Solvable ? "OK" : "NOT SOLVABLE")}, {row.report.ArrowCount} arrows, " +
                      $"{row.report.Layers} layers, {row.report.FreeAtStart} free at start" +
                      (string.IsNullOrEmpty(row.errors) ? "" : "  (has invalid arrows)");
                EditorGUILayout.LabelField(label);
                int index = _files.FindIndex(f => f.name == row.file);
                if (index >= 0 && GUILayout.Button("Edit", GUILayout.Width(50)))
                {
                    loadIndex = index;
                    LoadFile(_files[index]);
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        private void CheckAll()
        {
            RefreshFiles();
            _checked.Clear();
            foreach (var file in _files)
            {
                try
                {
                    var data = LevelLoader.Parse(file);
                    var errors = new List<string>();
                    var report = LevelSolver.Solve(data, errors);
                    string errorText = string.Join("\n", errors);
                    _checked.Add((file.name, data, report, errorText));
                    Debug.Log($"[{file.name}] {report.Summary()}" + (errors.Count > 0 ? $"\nInvalid arrows:\n{errorText}" : ""));
                }
                catch (Exception e)
                {
                    _checked.Add((file.name, null, null, e.Message));
                    Debug.LogError($"[{file.name}] {e.Message}");
                }
            }
        }

        // ================================================================== state helpers

        private void NewEmpty(int w, int h)
        {
            level = new LevelData { width = w, height = h, arrows = new ArrowEntry[0] };
            _message = null;
        }

        /// <summary>Every edit goes through here: snapshot for Undo, apply, re-run the solver.</summary>
        private void Change(Action edit)
        {
            PushUndo();
            edit();
            Resolve();
            Repaint();
        }

        private void Resolve()
        {
            level.arrows ??= new ArrowEntry[0];
            int fixedCount = LockDirections();
            if (fixedCount > 0)
                ShowMessage($"Fixed {fixedCount} arrow(s) whose head was turned away from the body. " +
                            "Heads now follow the body; Save to keep it.", MessageType.Warning);
            var errors = new List<string>();
            _report = LevelSolver.Solve(level, errors);
            _issues = string.Join("\n", errors);
        }

        /// <summary>
        /// The rule: an arrow longer than 1 cell must point the way its last body segment runs
        /// (from the cell behind the head into the head), so it never "turns" at the very end.
        /// Applied after every edit, load and generate, so a bad arrow can't exist in the editor.
        /// Returns how many arrows it had to fix.
        /// </summary>
        private int LockDirections()
        {
            int count = 0;
            foreach (var a in level.arrows)
            {
                if (a?.cells == null || a.cells.Length < 4) continue;
                var step = CellOf(a, 0) - CellOf(a, 1);
                if (Mathf.Abs(step.x) + Mathf.Abs(step.y) != 1) continue; // broken body: the solver reports it
                string want = DirOf(step);
                if (Normalize(a.dir) == want) continue;
                a.dir = want;
                count++;
            }
            return count;
        }

        private void PushUndo()
        {
            _undo.Add(LevelJsonWriter.ToJson(level));
            if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
        }

        private void Undo()
        {
            if (_undo.Count == 0) return;
            level = JsonUtility.FromJson<LevelData>(_undo[_undo.Count - 1]);
            _undo.RemoveAt(_undo.Count - 1);
            Resolve();
        }

        private void ShowMessage(string text, MessageType type)
        {
            _message = text;
            _messageType = type;
        }

        private int ArrowAt(Vector2Int cell)
        {
            for (int i = 0; i < level.arrows.Length; i++)
            {
                var c = level.arrows[i].cells;
                if (c == null) continue;
                for (int k = 0; k + 1 < c.Length; k += 2)
                    if (c[k] == cell.x && c[k + 1] == cell.y) return i;
            }
            return -1;
        }

        private Vector2Int MouseToCell(Vector2 mouse)
        {
            int x = Mathf.FloorToInt((mouse.x - _gridRect.x) / _cell);
            int yFromTop = Mathf.FloorToInt((mouse.y - _gridRect.y) / _cell);
            return new Vector2Int(x, level.height - 1 - yFromTop); // grid y goes up, GUI y goes down
        }

        private Rect CellRect(int x, int y) =>
            new Rect(_gridRect.x + x * _cell, _gridRect.y + (level.height - 1 - y) * _cell, _cell, _cell);

        private static Rect Shrink(Rect r, float by) => new Rect(r.x + by, r.y + by, r.width - by * 2f, r.height - by * 2f);

        private static Vector2Int CellOf(ArrowEntry a, int k) => new Vector2Int(a.cells[k * 2], a.cells[k * 2 + 1]);

        private static int[] Flatten(List<Vector2Int> cells)
        {
            var flat = new int[cells.Count * 2];
            for (int k = 0; k < cells.Count; k++) { flat[k * 2] = cells[k].x; flat[k * 2 + 1] = cells[k].y; }
            return flat;
        }

        private static string DirOf(Vector2Int offset)
        {
            int i = Array.IndexOf(Offsets, offset);
            return i >= 0 ? Directions[i] : "Up";
        }

        private static string Normalize(string dir)
        {
            foreach (var d in Directions)
                if (string.Equals(d, dir, StringComparison.OrdinalIgnoreCase)) return d;
            return "Up";
        }

        private static string Glyph(string dir) => Normalize(dir) switch
        {
            "Up" => "↑", "Down" => "↓", "Left" => "←", _ => "→"
        };

        /// <summary>Same color formula as GridView, so colors match the game (arrow index = id).</summary>
        private static Color ColorFor(int id) => Color.HSVToRGB((id * 0.618034f) % 1f, 0.6f, 0.95f);
    }
}
