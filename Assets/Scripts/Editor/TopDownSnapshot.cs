using System.IO;
using UnityEditor;
using UnityEngine;

namespace ArrowEscape.EditorTools
{
    /// <summary>
    /// Select an object in the scene, then Tools > Arrow Escape > Snapshot Selected (Top-down).
    /// Renders it alone, from straight above (orthographic), with its forward (+Z) pointing up in the image,
    /// on a transparent background. Saves Assets/Snapshots/{name}.png, imported as a Sprite.
    /// </summary>
    public static class TopDownSnapshot
    {
        private const int Size = 1024;           // output is Size x Size pixels
        private const float Padding = 1.08f;     // a little space around the object
        private const int TempLayer = 31;        // used to render only the selected object

        [MenuItem("Tools/Arrow Escape/Snapshot Selected (Top-down)")]
        private static void Snapshot()
        {
            var target = Selection.activeGameObject;
            var renderers = target != null ? target.GetComponentsInChildren<Renderer>() : null;
            if (renderers == null || renderers.Length == 0)
            {
                EditorUtility.DisplayDialog("Snapshot", "Select an object with a visible mesh in the scene first.", "OK");
                return;
            }

            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);

            // Put the object on a spare layer so the camera sees nothing else.
            var oldLayers = new int[renderers.Length];
            for (int i = 0; i < renderers.Length; i++) { oldLayers[i] = renderers[i].gameObject.layer; renderers[i].gameObject.layer = TempLayer; }

            var camGo = new GameObject("SnapshotCamera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>();
            var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            try
            {
                var t = target.transform;
                float radius = bounds.extents.magnitude;
                cam.orthographic = true;
                cam.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.z, 0.01f) * Padding;
                cam.transform.SetPositionAndRotation(bounds.center + t.up * (radius * 2f), Quaternion.LookRotation(-t.up, t.forward));
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = radius * 4f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f); // transparent
                cam.cullingMask = 1 << TempLayer;
                cam.allowHDR = false;
                cam.targetTexture = rt;
                cam.Render();

                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                tex.Apply();
                RenderTexture.active = previous;

                Directory.CreateDirectory(Path.Combine(Application.dataPath, "Snapshots"));
                string assetPath = AssetDatabase.GenerateUniqueAssetPath($"Assets/Snapshots/{target.name}.png");
                File.WriteAllBytes(Path.Combine(Application.dataPath, "..", assetPath), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);

                AssetDatabase.ImportAsset(assetPath);
                if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    importer.alphaIsTransparency = true;
                    importer.SaveAndReimport();
                }
                EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Sprite>(assetPath));
                Debug.Log($"Saved {assetPath}");
            }
            finally
            {
                for (int i = 0; i < renderers.Length; i++) renderers[i].gameObject.layer = oldLayers[i];
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(camGo);
            }
        }
    }
}
