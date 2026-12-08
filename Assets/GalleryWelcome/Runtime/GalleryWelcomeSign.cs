using UnityEngine;

namespace InnerFrame.Gallery
{
    /// <summary>Serialization compatibility for the retired lectern asset. The Gallery no
    /// longer loads this prefab. The shared PlayerMenu owns the arrival picker and visit.</summary>
    public sealed class GalleryWelcomeSign : MonoBehaviour
    {
        public Texture2D paintedIcons;
        public Font paintedFont;
        public Sprite woodButton;

        public static GalleryWelcomeSign Current => null;

        // A development scene may still have a manually placed legacy prefab. Suppress
        // its meshes and colliders immediately, before the first physics or render pass.
        void Awake()
        {
            if (!Application.isPlaying) return;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        // Also used by the controller overview, independently of the retired prefab.
        public static RectTransform Rect(Transform parent, string name, Vector2 at, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = at; rect.sizeDelta = size; return rect;
        }
    }
}
