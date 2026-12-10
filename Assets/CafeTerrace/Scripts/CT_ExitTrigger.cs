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
        /// <summary>The card's first answer: what the visitor agrees to, named (was VG_ExitFlow.Follow, "Follow Vincent").</summary>
        public const string GoOn = "Follow Vincent to The Starry Night"; // PLACEHOLDER (Serena's words)
        /// <summary>Wall-clock seconds from the visitor's choice to the gold. Nothing pauses, resets or extends it.</summary>
        public const float GoldSeconds = 10f;
        public VG_ExitFlow Flow { get; private set; }
        public VG_Lead Lead { get; private set; }
        public Button FinishButton { get; private set; }

        CT_Bootstrap cafe;
        SpeechToProxy talker;
        Transform finishPlate, speakerFigure;
        Transform figure;
        Animator animator;
        bool guided, finished, reached;
        float goAt = -1f;   // Time.realtimeSinceStartup when the visitor chose to go (Flow.SetOff, from Flow.Pick)
        /// <summary>GoldSeconds of wall clock have passed since the visitor chose to go.</summary>
        public bool GoldDue => goAt >= 0f && Time.realtimeSinceStartup - goAt >= GoldSeconds;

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
            figure = talker != null ? talker.transform.Find("Figure") : MakeFigure();
            speakerFigure = figure;
            animator = figure != null ? figure.GetComponentInChildren<Animator>() : null;
            if (animator == null || next == null) guided = false;
            if (guided) MakeLead();

            Flow = gameObject.AddComponent<VG_ExitFlow>();
            Flow.next = next;
            Flow.askAfter = 0f;
            Flow.Over = () => finished;
            Flow.Ask = OpenChoice;
            Flow.goldAfter = 10f;   // seconds of walking, or the far end of this walk, whichever is first (was the far end only: about 22 s)
            // He leads the visitor who chose Follow, as in the Bedroom and Starry Night: at their pace, waiting when they
            // fall behind. Set as the flow sets off, not in MakeLead: the room's shared walk (StepRoomWalk) has no follower.
            // THE GOLD DOES NOT WAIT FOR HIM (2026-12-10): GoldSeconds of wall clock from the choice, then the gold, then the
            // next painting. Was: Walk true at the street's end, or goldAfter seconds of the flow's walking clock, which stops
            // while he waits for a visitor who lags (CanContinueWalk) or the menu is open (MenuOpen): standing still, it never came.
            // He still walks, waits and talks as before; once the time is up neither of those can hold the gold back.
            Flow.SetOff = () => { goAt = Time.realtimeSinceStartup; Lead.Visitor = () => Flow.View != null ? Flow.View : (Camera.main != null ? Camera.main.transform : null); SetOff(); };
            Flow.CanContinueWalk = () => GoldDue || Lead == null || Lead.CanContinueWithVisitor();
            var menuOpen = Flow.MenuOpen;
            Flow.MenuOpen = () => !(Flow.Now == VG_ExitFlow.Beat.Walking && GoldDue) && menuOpen();
            Flow.Offers = () => true;   // only once the visitor asks, at the finish plate or by joining him down the street
            Flow.Walk = dt => { StepLead(dt); return GoldDue; };
            Flow.Stop = () => Lead.Hold();
            Flow.Focus = () => Lead != null ? Lead.body.position + Vector3.up * 1.25f : (Vector3?)null;
            Flow.ShowVincent = shown => Lead.body.gameObject.SetActive(shown);
            BuildFinishButton();
        }

        /// <summary>His walk down the street, on his figure.</summary>
        void MakeLead()
        {
            if (Lead != null || animator == null) return;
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
            actor.localScale = Vector3.one;   // 1.70 m, as CT_Bootstrap.MeetVincent (#233)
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
            // BlocksSceneInput, not MenuOpen (as the card's Picked, below): MenuOpen also counts any controller ray resting on
            // any shown panel (Vincent's subtitle, a hint plate), so with the idle hand on one the plate dropped every press
            if (finished || PlayerMenu.BlocksSceneInput || SceneFader.IsFading || (talker != null && talker.IsBusy)) return;
            finished = true;
            if (talker != null)
            {
                talker.enabled = false;
                var caption = talker.GetComponentInChildren<VanGoghCaption>();
                if (caption != null) caption.gameObject.SetActive(false);
            }
            finishPlate.gameObject.SetActive(false);
        }

        /// <summary>
        /// The second way to the card, beside the Finish plate (which stays): the visitor has taken Vincent's cup at the table
        /// (CT_Coffee). He asks there; the card opens at once. An explicit action of the visitor's, never coming near. His talker
        /// stays on: he is saying his question as the card opens. False when the visit is already finished or not ready.
        /// </summary>
        public bool OfferWayOn()
        {
            if (Flow == null || finished) return false;
            finished = true;
            finishPlate.gameObject.SetActive(false);
            Debug.Log($"[CT] way on offered at the table (next {Flow.next ?? "none"})");
            return true;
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
            bool onward = guided || joined;
            string[] answers = onward ? new[] { GoOn, VG_ExitFlow.Back } : new[] { VG_ExitFlow.Back };
            Flow.card = VG_ChoiceCard.Make(cafe.transform, ui, "Vincent",
                onward ? "Shall we walk a little farther into the night?" : "Ready to return to the Gallery?", answers);
            Flow.card.Picked += answer =>
            {
                // BlocksSceneInput, not MenuOpen: MenuOpen also counts a controller ray resting on any panel, and the ray
                // that presses a button always rests on the card's own panel (VG_ChoiceCard), so every press was dropped.
                if (Flow.CardOpen && !PlayerMenu.BlocksSceneInput && !SceneFader.IsFading)
                    Flow.Pick(onward ? answer : 1);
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
            // asked at the coffee table (CT_Coffee.AskedAtTable): his way starts from the table, not back by his easel (path[0])
            var coffee = FindAnyObjectByType<CT_Coffee>();
            if (coffee != null && coffee.AskedAtTable && Lead.path != null && Lead.path.Length > 1 && Lead.State == VG_LeadState.Idle)
            {
                var rest = new Vector3[Lead.path.Length - 1];
                Array.Copy(Lead.path, 1, rest, 0, rest.Length);
                Lead.path = rest;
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
                FinishButton.interactable = !PlayerMenu.BlocksSceneInput && !SceneFader.IsFading && (talker == null || !talker.IsBusy);
            }
            Flow.Step(Time.deltaTime);
            StepRoomWalk(Time.deltaTime);
        }

        // ------------------------------------------------------------------------ his walk, shared with the room (CafeLink)

        const float CatchUpAfter = 0.3f, LateAfter = 4f, CatchUpPace = 1.5f;   // metres behind the room's, on the way already when you came in; times his pace
        const float JoinDistance = 3f;                                          // metres from him at the street's end
        bool roomWalking, cameLate, joined;
        float roomWalked;

        /// <summary>Start has run (CafeLink waits for it).</summary>
        public bool Ready => Flow != null;
        /// <summary>He has set off here, for whoever asked; and how far he has come, metres (CafeLink sends both).</summary>
        public bool VincentLeft => Lead != null && Lead.State != VG_LeadState.Idle;
        public float VincentWalked => Lead != null ? Lead.Walked : 0f;

        /// <summary>
        /// He has set off in the room, and has come this far (CafeLink, every frame). Someone followed him, so he walks here
        /// too. Only his walk is shared: the gold and the way on stay with the player who chose them.
        /// </summary>
        public void ShareRoom(bool walking, float walked)
        {
            if (walking && !roomWalking) { roomWalking = true; cameLate = walked > LateAfter; }
            roomWalked = Mathf.Max(roomWalked, walked);
        }

        /// <summary>Another player followed him: he walks here as well, and waits at the street's end. Come up to him there
        /// and he offers the way on, as he did to them.</summary>
        void StepRoomWalk(float dt)
        {
            if (!roomWalking || animator == null) return;
            if (Flow.Now == VG_ExitFlow.Beat.Walking || Flow.Now == VG_ExitFlow.Beat.Gold) return;   // the flow steps him
            if (!VincentLeft)
            {
                if (talker != null && talker.IsBusy) return;   // he finishes talking with you first, then catches up
                MakeLead();
                SetOff();
                if (cameLate) // already on his way when you came in: where he is now, at once
                    for (int i = 0; i < 1000 && Lead.Moving && Lead.Walked < roomWalked - 0.1f; i++) Lead.Step(0.05f);
            }
            StepLead(dt);
            if (Lead.State != VG_LeadState.Arrived || finished || Flow.next == null) return;
            var eye = Camera.main;
            if (eye == null) return;
            Vector3 gap = Lead.body.position - eye.transform.position;
            gap.y = 0f;
            if (gap.magnitude > JoinDistance) return;
            joined = true;
            FinishVisit();
        }

        /// <summary>One step of his walk, kept with the room's: a little faster when he is behind (the menu was open here,
        /// or he was still talking with you).</summary>
        void StepLead(float dt)
        {
            float behind = roomWalked - Lead.Walked;
            Lead.Step(behind > CatchUpAfter ? dt * CatchUpPace : dt);
        }

        void OnTriggerEnter(Collider other)
        {
            if (reached || other.GetComponentInParent<CharacterController>() == null) return;
            reached = true;
            Reached?.Invoke(this);
        }
    }
}
