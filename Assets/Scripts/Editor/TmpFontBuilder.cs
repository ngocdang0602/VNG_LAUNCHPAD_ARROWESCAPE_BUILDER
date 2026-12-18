using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace ArrowEscape.EditorTools
{
    /// <summary>
    /// Makes a TextMeshPro font asset ("&lt;font&gt; SDF.asset") next to every .ttf / .otf in Assets/Fonts.
    ///
    ///   - Runs by itself whenever a font file lands in Assets/Fonts, and once when scripts compile.
    ///     It only creates what's missing; existing SDF assets (and your edits to them) are left alone.
    ///   - Tools > Arrow Escape > Make TMP Font Assets runs it by hand.
    ///   - Imports TMP Essential Resources first if the project doesn't have them yet
    ///     (TMP needs its shaders inside Assets to work in WebGL and Android builds).
    ///
    /// The assets are Dynamic SDF: basic Latin (A-Z, digits, punctuation) is baked in up front and any
    /// other character is added the first time it's shown. Works in the editor, WebGL and Android.
    /// </summary>
    public class TmpFontBuilder : AssetPostprocessor
    {
        private const string FontsFolder = "Assets/Fonts";
        private const int SamplingSize = 90, Padding = 9, AtlasSize = 1024;

        private static bool _scheduled;
        private static bool _waitingForEssentials;

        [MenuItem("Tools/Arrow Escape/Make TMP Font Assets")]
        public static void MakeAllMenu() => MakeAll(true);

        [InitializeOnLoadMethod]
        private static void OnScriptsLoaded() => Schedule();

        // A font was added or re-imported under Assets/Fonts: make its TMP asset.
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (var path in imported)
                if (IsFontFile(path)) { Schedule(); return; }
        }

        private static void Schedule()
        {
            if (_scheduled) return;
            _scheduled = true;
            EditorApplication.delayCall += () =>
            {
                _scheduled = false;
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                {
                    Schedule(); // busy: try again on the next editor tick
                    return;
                }
                if (FindFontsWithoutAsset().Count > 0) MakeAll(false);
            };
        }

        private static void MakeAll(bool fromMenu)
        {
            if (!EnsureEssentials()) return; // importing; MakeAll runs again when the import is done

            var todo = FindFontsWithoutAsset();
            if (todo.Count == 0)
            {
                if (fromMenu) Debug.Log($"Every font in {FontsFolder} already has a TMP font asset.");
                return;
            }

            var made = new List<string>();
            try
            {
                for (int i = 0; i < todo.Count; i++)
                {
                    EditorUtility.DisplayProgressBar("Making TMP font assets", Path.GetFileName(todo[i]), i / (float)todo.Count);
                    if (MakeOne(todo[i])) made.Add(Path.GetFileNameWithoutExtension(todo[i]));
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                AssetDatabase.SaveAssets();
            }

            if (made.Count > 0)
                Debug.Log($"Made {made.Count} TMP font asset(s) in {FontsFolder}: {string.Join(", ", made)}.");
        }

        private static bool MakeOne(string fontPath)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            if (font == null) { Debug.LogWarning($"Couldn't load {fontPath} as a font."); return false; }

            var asset = TMP_FontAsset.CreateFontAsset(font, SamplingSize, Padding, GlyphRenderMode.SDFAA,
                                                      AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, true);
            if (asset == null) return false; // TMP already logged why

            string name = Path.GetFileNameWithoutExtension(fontPath) + " SDF";
            asset.name = name;

            // Bake the characters the game uses so the first frame doesn't stall; others still get added on demand.
            asset.TryAddCharacters(BasicLatin());

            // The full shader (not the Mobile one) so Outline / Glow / Underlay are available for the HUD's style.
            var sdf = Shader.Find("TextMeshPro/Distance Field");
            if (sdf != null) asset.material.shader = sdf;

            AssetDatabase.CreateAsset(asset, AssetPathFor(fontPath));
            asset.material.name = name + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            for (int i = 0; i < asset.atlasTextures.Length; i++)
            {
                var tex = asset.atlasTextures[i];
                if (tex == null) continue;
                tex.name = name + " Atlas" + (i > 0 ? " " + i : "");
                AssetDatabase.AddObjectToAsset(tex, asset);
            }
            EditorUtility.SetDirty(asset);
            return true;
        }

        /// <summary>True if TMP's essentials are in the project. Otherwise starts importing them and returns false.</summary>
        private static bool EnsureEssentials()
        {
            if (AssetDatabase.FindAssets("t:TMP_Settings").Length > 0) return true;
            if (_waitingForEssentials) return false;

            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TMP_FontAsset).Assembly);
            string package = info != null ? info.resolvedPath + "/Package Resources/TMP Essential Resources.unitypackage" : null;
            if (package == null || !File.Exists(package))
            {
                Debug.LogError("TextMeshPro essentials are missing and the package file wasn't found. " +
                               "Use Window > TextMeshPro > Import TMP Essential Resources, then Tools > Arrow Escape > Make TMP Font Assets.");
                return false;
            }

            _waitingForEssentials = true;
            AssetDatabase.importPackageCompleted += OnEssentialsImported;
            AssetDatabase.importPackageFailed += OnEssentialsFailed;
            Debug.Log("Importing TMP Essential Resources (needed once per project)...");
            AssetDatabase.ImportPackage(package, false);
            return false;
        }

        private static void OnEssentialsImported(string packageName)
        {
            StopWaiting();
            EditorApplication.delayCall += () => MakeAll(false);
        }

        private static void OnEssentialsFailed(string packageName, string error)
        {
            StopWaiting();
            Debug.LogError($"Importing TMP Essential Resources failed: {error}");
        }

        private static void StopWaiting()
        {
            _waitingForEssentials = false;
            AssetDatabase.importPackageCompleted -= OnEssentialsImported;
            AssetDatabase.importPackageFailed -= OnEssentialsFailed;
        }

        // ---------------------------------------------------------------- helpers

        private static List<string> FindFontsWithoutAsset()
        {
            var list = new List<string>();
            if (!AssetDatabase.IsValidFolder(FontsFolder)) return list;
            foreach (var guid in AssetDatabase.FindAssets("t:Font", new[] { FontsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (IsFontFile(path) && AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPathFor(path)) == null) list.Add(path);
            }
            list.Sort();
            return list;
        }

        private static bool IsFontFile(string path)
        {
            if (!path.StartsWith(FontsFolder + "/")) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".ttf" || ext == ".otf";
        }

        private static string AssetPathFor(string fontPath) =>
            Path.GetDirectoryName(fontPath).Replace('\\', '/') + "/" + Path.GetFileNameWithoutExtension(fontPath) + " SDF.asset";

        private static string BasicLatin()
        {
            var chars = new char[126 - 32 + 1];
            for (int c = 32; c <= 126; c++) chars[c - 32] = (char)c;
            return new string(chars);
        }
    }
}
