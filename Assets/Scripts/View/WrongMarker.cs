using System.Collections;
using UnityEngine;

namespace ArrowEscape.View
{
    /// <summary>
    /// The "X" that appears where a blocked arrow hit something. Spawned by GridView.
    /// Pops in (0 -> 1.2 -> 1), holds, shrinks away, then deletes itself.
    /// Uses only scale, so it works with any prefab (sprite, 3D model...) without needing a fading material.
    /// </summary>
    public class WrongMarker : MonoBehaviour
    {
        /// <param name="prefab">Your X. Null = a placeholder made of two red bars.</param>
        /// <param name="size">World size (the placeholder is 1 unit wide; a prefab is scaled by this).</param>
        public static WrongMarker Spawn(Transform parent, Vector3 localPosition, GameObject prefab, float size, Color color, float hold)
        {
            var root = new GameObject("WrongMarker");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;

            if (prefab != null)
            {
                Instantiate(prefab, root.transform, false);
            }
            else
            {
                // Placeholder: two crossed bars.
                for (int i = 0; i < 2; i++)
                {
                    var bar = BlockFactory.Create(PrimitiveType.Cube, $"Bar_{i}", root.transform, color).transform;
                    bar.localScale = new Vector3(1f, 0.2f, 0.1f);
                    bar.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 45f : -45f);
                }
            }

            var marker = root.AddComponent<WrongMarker>();
            marker.StartCoroutine(marker.Play(size, hold));
            return marker;
        }

        private IEnumerator Play(float size, float hold)
        {
            var full = Vector3.one * size;

            const float popTime = 0.14f;
            for (float t = 0f; t < popTime; t += Time.deltaTime)
            {
                float k = t / popTime;
                float s = k < 0.6f ? Mathf.Lerp(0f, 1.2f, k / 0.6f) : Mathf.Lerp(1.2f, 1f, (k - 0.6f) / 0.4f);
                transform.localScale = full * s;
                yield return null;
            }
            transform.localScale = full;

            yield return new WaitForSeconds(hold);

            const float outTime = 0.15f;
            for (float t = 0f; t < outTime; t += Time.deltaTime)
            {
                transform.localScale = full * (1f - t / outTime);
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}
