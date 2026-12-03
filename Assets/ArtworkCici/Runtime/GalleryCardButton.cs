using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace InnerFrame.ArtworkCici
{
    // Keep the authored Button, collider and XRI select binding. Feedback must never
    // resize a hit box, add a ray target, or turn a hover into a selection.
    [RequireComponent(typeof(Button))]
    public class GalleryCardButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler
    {
        Button button;
        XRSimpleInteractable xr;
        GalleryDetailPlacement detail;
        ArtworkCiciActions owner;
        Image focus;
        readonly HashSet<int> pointers = new HashSet<int>();
        readonly HashSet<int> held = new HashSet<int>();
        readonly HashSet<Component> hands = new HashSet<Component>();
        float emphasis, pressedUntil, nextImpulse;
        int lastClick = -1, longRayFrame = -1;
#if UNITY_EDITOR
        static int mouseFrame = -1;
        static GalleryCardButton mouseTarget;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetMouse()
        {
            mouseTarget = null;
            mouseFrame = -1;
        }
#endif
        public bool IsHighlighted => isActiveAndEnabled && !PlayerMenu.ModalOpen && !SceneFader.IsFading &&
            button && button.IsInteractable() && (longRayFrame == Time.frameCount || hands.Count != 0 || pointers.Count != 0 || MouseOver());
        public bool IsPressed => isActiveAndEnabled && (held.Count != 0 || Time.unscaledTime < pressedUntil);

        void Awake()
        {
            button = GetComponent<Button>();
            xr = GetComponent<XRSimpleInteractable>();
            detail = GetComponentInParent<GalleryDetailPlacement>(true);
            owner = GetComponentInParent<ArtworkCiciActions>(true);
#if UNITY_EDITOR
            // The fixed More placard is clicked by DesktopTestRig. The floating
            // close button belongs to the UI module, which fires on release.
            if (!UnityEngine.XR.XRSettings.isDeviceActive && button.targetGraphic)
                button.targetGraphic.raycastTarget = detail != null;
#endif
            focus = MakeRing();
            focus.enabled = false;
            button.onClick.AddListener(Clicked);
        }

        Image MakeRing()
        {
            var ring = new GameObject("Artwork focus", typeof(RectTransform)).AddComponent<Image>();
            ring.gameObject.layer = gameObject.layer;
            var rect = ring.rectTransform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.anchoredPosition = Vector2.zero;
            ring.sprite = MenuLook.Rounded;
            ring.type = Image.Type.Sliced;
            ring.fillCenter = false;
            ring.pixelsPerUnitMultiplier = 5f;
            ring.raycastTarget = false;
            if (button.targetGraphic) ring.material = button.targetGraphic.material;
            return ring;
        }

        void OnEnable()
        {
            if (!xr) return;
            xr.hoverEntered.AddListener(HoverEnter);
            xr.hoverExited.AddListener(HoverExit);
        }

        void OnDisable()
        {
            if (xr)
            {
                xr.hoverEntered.RemoveListener(HoverEnter);
                xr.hoverExited.RemoveListener(HoverExit);
            }
            pointers.Clear();
            held.Clear();
            hands.Clear();
            longRayFrame = -1;
#if UNITY_EDITOR
            if (mouseTarget == this) ResetMouse();
#endif
            emphasis = pressedUntil = 0;
            if (focus) focus.enabled = false;
        }

        void OnDestroy() { if (button) button.onClick.RemoveListener(Clicked); }

        void LateUpdate()
        {
            float previous = emphasis;
            bool down = IsPressed;
            emphasis = Mathf.MoveTowards(previous, down || IsHighlighted ? 1f : 0f, 12f * Time.unscaledDeltaTime);
            if (emphasis == 0f && previous == 0f) return;
            focus.enabled = emphasis > 0f;
            focus.rectTransform.sizeDelta = Vector2.one * (down ? -2f : 7f * emphasis);
            var tint = down ? new Color(1f, .92f, .60f) : MenuLook.Star;
            tint.a = emphasis;
            focus.color = tint;
        }

        void Clicked()
        {
            if (lastClick == Time.frameCount) return;
            lastClick = Time.frameCount;
            pressedUntil = Time.unscaledTime + .10f;
            // Close hides its parent immediately. Let the painted edge finish
            // its short, non-interactive ripple on the still-visible wall canvas.
            if (!detail || !owner || !owner.isActiveAndEnabled) return;
            var ring = MakeRing();
            ring.rectTransform.sizeDelta = Vector2.one * 2f;
            var size = ring.rectTransform.rect.size;
            ring.rectTransform.SetParent(owner.transform, true);
            ring.rectTransform.anchorMin = ring.rectTransform.anchorMax = Vector2.one * .5f;
            ring.rectTransform.sizeDelta = size;
            owner.StartCoroutine(FadeEdge(ring));
        }

        static IEnumerator FadeEdge(Image ring)
        {
            var scale = ring.transform.localScale;
            for (float t = 0f; ring && t < 1f; t += Time.unscaledDeltaTime / .15f)
            {
                var gold = MenuLook.Star;
                gold.a = 1f - t;
                ring.color = gold;
                ring.transform.localScale = scale * (1f + .24f * t);
                yield return null;
            }
            if (ring) Destroy(ring.gameObject);
        }

        static Transform Origin(Component actor)
        {
            if (actor is NearFarInteractor hand && hand.curveOrigin) return hand.curveOrigin;
            if (actor is XRRayInteractor ray && ray.rayOriginTransform) return ray.rayOriginTransform;
            return actor.transform;
        }

        void HoverEnter(HoverEnterEventArgs args)
        {
            var actor = args.interactorObject as Component;
            if (IsLocalActor(actor) && CanPressFrom(Origin(actor).position)) hands.Add(actor);
        }

        void HoverExit(HoverExitEventArgs args) => hands.Remove(args.interactorObject as Component);

        public void OnPointerEnter(PointerEventData data) => pointers.Add(data.pointerId);
        public void OnPointerExit(PointerEventData data) => pointers.Remove(data.pointerId);
        public void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || !button.IsInteractable() || PlayerMenu.ModalOpen || SceneFader.IsFading) return;
            if (data is TrackedDeviceEventData tracked && tracked.interactor is Component actor)
            {
                if (!IsLocalActor(actor) || !CanPressFrom(Origin(actor).position)) return;
                Pulse(actor);
            }
            held.Add(data.pointerId);
        }
        public void OnPointerUp(PointerEventData data) => held.Remove(data.pointerId);

        void Pulse(Component actor)
        {
            // UI and the physics bridge can observe the same trigger. Use only
            // the initiating controller and never attempt a desktop vibration.
            if (!UnityEngine.XR.XRSettings.isDeviceActive || Time.unscaledTime < nextImpulse ||
                !(actor is XRBaseInputInteractor controller)) return;
            nextImpulse = Time.unscaledTime + .12f;
            controller.SendHapticImpulse(.32f, .045f);
        }

        bool MouseOver()
        {
#if UNITY_EDITOR
            if (detail || UnityEngine.XR.XRSettings.isDeviceActive || Cursor.lockState == CursorLockMode.Locked) return false;
            if (mouseFrame != Time.frameCount)
            {
                mouseFrame = Time.frameCount;
                mouseTarget = Mouse.current != null ? PointerTarget(Camera.main, Mouse.current.position.ReadValue()) : null;
            }
            return mouseTarget == this;
#else
            return false;
#endif
        }

        static GalleryCardButton PointerTarget(Camera camera, Vector2 screenPoint)
        {
            if (!camera || PlayerMenu.ModalOpen || SceneFader.IsFading) return null;
            var ray = camera.ScreenPointToRay(screenPoint);
            if (VG_PanelInteraction.BlocksRay(ray) ||
                !Physics.Raycast(ray, out var hit, InnerFrame.Gallery.GalleryPaintingPointer.MaxDistance, ~0, QueryTriggerInteraction.Ignore)) return null;
            var target = hit.collider.GetComponent<GalleryCardButton>();
            return target && target.CanPressFrom(camera.transform.position) ? target : null;
        }

        public static bool TryPressPointer(Camera camera, Vector2 screenPoint)
        {
            var target = PointerTarget(camera, screenPoint);
            return target && target.PointFrom(camera.transform.position, null, true);
        }

        // The Gallery casts its own room-length trigger ray beyond XRI's reach.
        // Frame-local hover expires even when the pointer disappears or a menu opens.
        public bool PointFrom(Vector3 origin, Component actor, bool press)
        {
            if ((actor != null && !IsLocalActor(actor)) || !CanPressFrom(origin) || PlayerMenu.ModalOpen ||
                SceneFader.IsFading || !isActiveAndEnabled) return false;
            if (!button) button = GetComponent<Button>();
            if (!button || !button.IsActive() || !button.IsInteractable()) return false;
            longRayFrame = Time.frameCount;
            // A UI pointer that is already down owns its release. A room ray,
            // DesktopTestRig and an XRI selection can otherwise all see one click.
            if (press && held.Count == 0 && (!Application.isPlaying || lastClick != Time.frameCount))
            {
                Pulse(actor);
                button.onClick.Invoke();
            }
            return true;
        }

        public static bool IsLocalActor(Component actor)
        {
            if (!actor) return false;
            var avatar = actor.GetComponentInParent<Fusion.NetworkObject>();
            return !avatar || (avatar.IsValid && avatar.HasStateAuthority);
        }

        // The movable detail has a plain rear. The physics route needs the
        // same front-side rule as the graphic raycaster.
        public bool CanPressFrom(Vector3 rayOrigin)
        {
            var panel = GetComponentInParent<GalleryDetailPlacement>(true);
            return !panel || Vector3.Dot(panel.transform.forward, rayOrigin - panel.transform.position) < 0f;
        }

        public void Press(SelectEnterEventArgs args)
        {
            var actor = args != null ? args.interactorObject as Component : null;
            if (actor) PointFrom(Origin(actor).position, actor, true);
        }
    }
}
