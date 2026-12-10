using UnityEngine;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// The café's sky, from 2026-12-09: Cici's painted night (Textures/CT_NightSky.png) on the dome CT_Bootstrap
    /// spawns (CT_Sky.prefab), and the frame's picture rendered against it (Textures/CT_FramePaintingNightSky.png).
    ///
    /// ONE SWITCH: `useNightPng` on Assets/CafeTerrace/Resources/CT_NightSky.prefab. Unticked, nothing here touches
    /// anything: the sky is exactly what CT_Sky.prefab makes, and the frame shows its first picture (CT_FramePainting.png).
    ///
    /// Ticked, when CT_FrameBootstrap stands the frame (its Start, after CT_Bootstrap's Awake has spawned the sky and
    /// before the first frame is drawn), it changes two things in the running scene and nothing on disk:
    ///  - the dome (CT_World/CT_Sky/Dome) draws with a copy of its own material in which only the night texture and its
    ///    amount come from `sky` (the image, at 1: it carries its own gradient); the dome's colours, its eye and its
    ///    shader stay as CT_Sky.mat has them;
    ///  - the frame's picture draws with a copy of its own material holding `framePicture`, so the picture's sky is the
    ///    sky round it.
    /// The generated stars (CT_Sky's StarsSmall and StarsMedium) stay on; RenderSettings, the camera and CT_Layout are not
    /// touched. Unticking it on the running instance (in Play) puts back the very same materials at once.
    ///
    /// The texture reaches a build through this prefab: it is under Resources, and `sky` references the texture.
    /// </summary>
    public class CT_NightSky : MonoBehaviour
    {
        public const string PrefabName = "CT_NightSky";
        public const string NightTexId = "_NightTex", NightTexAmountId = "_NightTexAmount", PictureId = "_BaseMap";

        [Tooltip("Ticked: the café's sky is Cici's painted night (CT_NightSky.png, 2026-12-09) and the frame's picture is the " +
                 "one rendered against it. Unticked: the sky exactly as CT_Sky.prefab makes it, and the frame's first picture.")]
        public bool useNightPng = true;

        [Tooltip("The dome's shader with the night texture (CT_NightSky.png) and its amount. Only those two are used.")]
        public Material sky;

        [Tooltip("The frame's picture rendered against this sky (CT_FramePicture renders it while this switch is on).")]
        public Texture2D framePicture;

        public MeshRenderer Dome { get; private set; }
        public Renderer Overlay { get; private set; }
        /// <summary>The dome's and the picture's own materials, as found: what unticking puts back.</summary>
        public Material OwnSky { get; private set; }
        public Material OwnPicture { get; private set; }
        /// <summary>The night sky is on the dome now.</summary>
        public bool On { get; private set; }

        Material skyCopy, pictureCopy;
        bool bound;

        /// <summary>From the prefab under Resources, on what CT_Bootstrap spawned and on the frame's picture. Null, with
        /// nothing changed, when the prefab is missing.</summary>
        public static CT_NightSky Spawn(CT_Bootstrap cafe, CT_PerspectiveFrame window, Transform parent)
        {
            var prefab = Resources.Load<CT_NightSky>(PrefabName);
            if (prefab == null) { Debug.LogWarning($"[CT] No Resources/{PrefabName}: the café keeps its first sky."); return null; }
            var sky = Instantiate(prefab, parent);
            sky.name = PrefabName;
            sky.Bind(cafe, window);
            return sky;
        }

        public void Bind(CT_Bootstrap cafe, CT_PerspectiveFrame window)
        {
            var dome = cafe != null && cafe.World != null ? cafe.World.Find("CT_Sky/Dome") : null;
            Dome = dome != null ? dome.GetComponent<MeshRenderer>() : null;
            OwnSky = Dome != null ? Dome.sharedMaterial : null;
            Overlay = window != null ? window.overlay : null;
            OwnPicture = Overlay != null ? Overlay.sharedMaterial : null;
            bound = true;
            Refresh();
        }

        /// <summary>Applies the switch as it is now. Anything missing (no dome, no material, no texture): the first sky.</summary>
        public void Refresh()
        {
            Texture night = sky != null ? sky.GetTexture(NightTexId) : null;
            bool on = useNightPng && Dome != null && OwnSky != null && night != null;
            if (on)
            {
                if (skyCopy == null) skyCopy = new Material(OwnSky) { name = OwnSky.name + " (CT_NightSky)" };
                skyCopy.SetTexture(NightTexId, night);
                skyCopy.SetFloat(NightTexAmountId, sky.GetFloat(NightTexAmountId));
                Dome.sharedMaterial = skyCopy;
                if (Overlay != null && OwnPicture != null && framePicture != null)
                {
                    if (pictureCopy == null) pictureCopy = new Material(OwnPicture) { name = OwnPicture.name + " (CT_NightSky)" };
                    pictureCopy.SetTexture(PictureId, framePicture);
                    Overlay.sharedMaterial = pictureCopy;
                }
            }
            else
            {
                if (Dome != null && OwnSky != null) Dome.sharedMaterial = OwnSky;
                if (Overlay != null && OwnPicture != null) Overlay.sharedMaterial = OwnPicture;
            }
            On = on;
        }

        void OnValidate()
        {
            if (bound && Application.isPlaying) Refresh();   // the switch ticked or unticked on the running instance
        }

        void OnDestroy()
        {
            if (Dome != null && Dome.sharedMaterial == skyCopy) Dome.sharedMaterial = OwnSky;
            if (Overlay != null && Overlay.sharedMaterial == pictureCopy) Overlay.sharedMaterial = OwnPicture;
            foreach (var copy in new[] { skyCopy, pictureCopy })
                if (copy != null) { if (Application.isPlaying) Destroy(copy); else DestroyImmediate(copy); }
        }
    }
}
