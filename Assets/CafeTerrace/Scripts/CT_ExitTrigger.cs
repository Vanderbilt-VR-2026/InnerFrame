using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace InnerFrame.CafeTerrace
{
    /// <summary>The Exit box in CT_Set marks the far end of Vincent's walk. The visitor finishes at the easel.</summary>
    public class CT_ExitTrigger : MonoBehaviour
    {
        public static event Action<CT_ExitTrigger> Reached;
        public VG_ExitFlow Flow { get; private set; }
        public VG_Lead Lead { get; private set; }
        public Button FinishButton { get; private set; }

        CT_Bootstrap cafe;
        SpeechToProxy talker;
        Transform finishPlate, speakerFigure;
        bool guided, finished, reached;

        void Start()
        {
            cafe = FindAnyObjectByType<CT_Bootstrap>();
            if (cafe == null || !transform.IsChildOf(cafe.World)) return;

            // Capture the actual departure once. The gold can time out while a slow Bedroom session is leaving.
            // Follow Vincent mode also arrives from the Gallery sign's Begin: he leads on from here too.
            guided = (SceneFader.IsFading && SceneFader.Instance.DepartureScene == VG_BedroomExit.Scene)
                     || InnerFrame.Gallery.GalleryExperience.Selected == InnerFrame.Gallery.GalleryExperience.Mode.Guided;
            var order = VG_StoryOrder.Load();
            string next = order != null ? order.NextReady(gameObject.scene.name) : null;

            // #218 creates the scene-owned Vincent under the bootstrap in Awake. Use his Figure and leave the easel.
            talker = cafe.GetComponentInChildren<SpeechToProxy>();
            Transform figure = talker != null ? talker.transform.Find("Figure") : MakeFigure();
            speakerFigure = figure;
            var animator = figure != null ? figure.GetComponentInChildren<Animator>() : null;
            if (animator == null || next == null) guided = false;
            if (guided)
            {
                Lead = figure.gameObject.AddComponent<VG_Lead>();
                Lead.body = figure;
                Lead.animator = animator;
                Lead.speed = VG_BedroomExit.Stride * animator.transform.lossyScale.x;
                float streetHeight = cafe.VincentPose.position.y;
                Lead.GroundHeight = (x, z) => streetHeight;
                // Layout metres. Leave the tables on the left, pass the pedestrians and skirt the carriage on its right.
                var l = cafe.layout;
                Lead.path = new[] { l.World(0.45f, -1f), l.World(0.45f, 5.8f), l.World(-1.0f, 9.1f),
                    l.World(-0.75f, 12.3f), l.World(1.35f, 16.0f), l.World(1.35f, l.exitCentre.y) };
            }

            Flow = gameObject.AddComponent<VG_ExitFlow>();
            Flow.next = next;
            Flow.askAfter = 0f;
            Flow.Over = () => finished;
            Flow.Ask = OpenChoice;
            Flow.goldAfter = float.PositiveInfinity;   // the far end of this walk starts the gold
            Flow.SetOff = SetOff;
            Flow.Walk = dt => { Lead.Step(dt); return Lead.State == VG_LeadState.Arrived; };
            Flow.Stop = () => Lead.Hold();
            Flow.Focus = () => Lead != null ? Lead.body.position + Vector3.up * 1.25f : (Vector3?)null;
            Flow.ShowVincent = shown => Lead.body.gameObject.SetActive(shown);
            BuildFinishButton();
        }

        Transform MakeFigure()
        {
            var prefab = Resources.Load<GameObject>("VG_Vincent");
            var model = prefab != null ? prefab.transform.Find("Figure") : null;
            if (model == null)
            {
                Debug.LogError("[CT] Missing VG_Vincent/Figure. Offering the Gallery return.", this);
                return null;
            }
            // Only the animated figure. The square already has an easel; the Bedroom quest and talker live on the prefab root.
            var actor = new GameObject("CT_ExitVincent").transform;
            actor.SetParent(cafe.transform, false);
            var pose = cafe.VincentPose;
            actor.SetPositionAndRotation(pose.position, Quaternion.LookRotation(cafe.SpawnPose.position - pose.position));
            actor.localScale = Vector3.one * (cafe.layout.worldScale / cafe.layout.rigScale);
            var figure = Instantiate(model, actor, false);
            var standIns = cafe.World.Find("CT_Placeholders");
            if (standIns != null)
                foreach (var r in standIns.GetComponentsInChildren<MeshRenderer>())
                    if (r.name == "PH_Vincent") r.gameObject.SetActive(false);
            return figure;
        }

        void BuildFinishButton()
        {
            if (FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem (XR UI)", typeof(EventSystem), typeof(XRUIInputModule));
            var rect = new GameObject("CT_FinishVisit", typeof(RectTransform)).GetComponent<RectTransform>();
            finishPlate = rect;
            rect.SetParent(cafe.transform, false);
            rect.gameObject.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            rect.position = cafe.PainterPose.position + cafe.layout.World(0.35f, -0.7f, 1.25f);
            rect.localScale = Vector3.one / VG_UI.UnitsPerMetre;
            rect.sizeDelta = new Vector2(0.64f, 0.105f) * VG_UI.UnitsPerMetre;
            rect.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
            rect.gameObject.AddComponent<GraphicRaycaster>();
            var face = rect.gameObject.AddComponent<Image>();
            face.sprite = MenuLook.PlateSprite;
            FinishButton = rect.gameObject.AddComponent<Button>();
            FinishButton.targetGraphic = face;
            FinishButton.onClick.AddListener(FinishVisit);
            var label = VG_UI.Label("Label", rect, MenuLook.Font, 0.025f, MenuLook.Text,
                new Vector2(0.5f, 0.5f), TextAnchor.MiddleCenter, null);
            label.text = "Finish visiting the café";
            VG_UI.Fit(label, Vector2.zero);
        }

        void FinishVisit()
        {
            if (finished || PlayerMenu.MenuOpen || SceneFader.IsFading || (talker != null && talker.IsBusy)) return;
            finished = true;
            if (talker != null)
            {
                talker.enabled = false;
                var caption = talker.GetComponentInChildren<VanGoghCaption>();
                if (caption != null) caption.gameObject.SetActive(false);
            }
            finishPlate.gameObject.SetActive(false);
        }

        bool OpenChoice()
        {
            var ui = talker != null ? talker.GetComponentInChildren<VG_DialogueUI>(true) : null;
            if (ui == null)
            {
                var source = Resources.Load<VanGoghCaption>("VG_Caption").dialogue;
                ui = Instantiate(source, cafe.transform);
                ui.autoStep = false;
            }
            // The actor-only fallback has no SpeechToProxy to bind a caption for the written invitation.
            if (ui.SpeakerAnchor == null && speakerFigure != null)
                ui.BindVincent(speakerFigure, speakerFigure, 1.99f);
            string[] answers = guided ? new[] { VG_ExitFlow.Follow, VG_ExitFlow.Back } : new[] { VG_ExitFlow.Back };
            Flow.card = VG_ChoiceCard.Make(cafe.transform, ui, "Vincent",
                guided ? "Shall we walk a little farther into the night?" : "Ready to return to the Gallery?", answers);
            Flow.card.Picked += answer =>
            {
                if (Flow.CardOpen && !PlayerMenu.MenuOpen && !SceneFader.IsFading)
                    Flow.Pick(guided ? answer : 1);
            };
            return false;   // a written invitation; no voice service needed
        }

        void SetOff()
        {
            if (talker != null)
            {
                var idle = talker.GetComponent<VincentAlive>();
                if (idle != null) idle.enabled = false;
                Lead.body.localScale = Vector3.one;
            }
            Lead.Begin();
        }

        void Update()
        {
            if (Flow == null) return;
            if (!finished)
            {
                var eye = Camera.main;
                if (eye != null)
                {
                    Vector3 facing = finishPlate.position - eye.transform.position;
                    facing.y = 0f;
                    if (facing.sqrMagnitude > 0.001f) finishPlate.rotation = Quaternion.LookRotation(facing);
                }
                FinishButton.interactable = !PlayerMenu.MenuOpen && !SceneFader.IsFading && (talker == null || !talker.IsBusy);
            }
            Flow.Step(Time.deltaTime);
        }

        void OnTriggerEnter(Collider other)
        {
            if (reached || other.GetComponentInParent<CharacterController>() == null) return;
            reached = true;
            Reached?.Invoke(this);
        }
    }
}
