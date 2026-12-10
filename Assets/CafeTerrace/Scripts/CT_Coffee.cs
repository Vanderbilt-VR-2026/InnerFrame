using System;
using System.Linq;
using UnityEngine;

namespace InnerFrame.CafeTerrace
{
    /// <summary>The coffee's beats, in order. Cancelled: the visit was finished before he set off.</summary>
    public enum CT_CoffeeStep { Waiting, Offering, Walking, SettingDown, AtTable, WalkingBack, Home, Cancelled }

    /// <summary>Why the visitor's Finish is waiting (CT_FrameQuest shows it on the hint plate): never silently.</summary>
    public enum CT_FinishWait { None, CupInHand, VincentComing }

    /// <summary>
    /// The Café's ending (Cici, 2026-12-09): a coffee from Vincent once the frame is planted where he stood.
    ///   1. Completion: the frame planted right (CT_FrameQuest enters NightWithoutBlack), with its gold edge and chime as
    ///      before. The objective line resolves there (CT_FrameQuest.TitleFound).
    ///   2. He offers: once his line for the plant has started and he is quiet, one line (LineCoffee); as it starts he walks
    ///      to Table_09 (VG_Lead, his Figure only, as CT_ExitTrigger walks him), turns to it and sets the cup down: it
    ///      appears on the table with a set-down sound. No handover: his hand bone is in VG_Vincent.prefab.
    ///   3. The cup (CT_Cup): taken with the grip; triggers while held, solid again on the table.
    ///   4. Drunk from at the mouth: a sip, the level drops, and at the first sip his one line (LineDrink).
    ///   5. Let go, it goes back to the table. Once it has been drunk from and is out of the hand he walks back to his easel
    ///      and invites the visitor on (LineBack; the plate names Charlyne's Finish plate, CT_FrameQuest.TitleFinish). The coffee is optional: nothing waits on it.
    ///
    /// THE WAY ON stays Charlyne's: the visitor presses "Finish visiting the café" (CT_ExitTrigger.FinishVisit) and her
    /// flow (VG_ExitFlow) asks. Nothing here presses it (docs/cafe-terrace/README.md: "Exploring should leave you in Café
    /// until you explicitly finish"). This only DELAYS that ask, from outside her file (Gate: her flow's public Over and
    /// MenuOpen, wrapped once her Start has set them):
    ///   - while the cup is in a hand, or while Vincent is away from his easel for the coffee (there, on the table, or on his
    ///     way back: her Follow walk starts from his easel), the card does not open; pressed meanwhile, the hint plate says
    ///     why (FinishWait), and Vincent, if he is at the table, comes back at once;
    ///   - a card already open hides while the cup is in a hand (her flow's own way of hiding it for the menu) and shows
    ///     again when it is let go.
    /// Never "the coffee must be drunk": a visitor who does not want it finishes as before. Finish pressed before he has
    /// set off: no coffee. Her own walk takes him (her Follow, or the room's shared walk when another player followed him,
    /// CafeLink): the coffee lets go of him at once (TakenByExit). While he is away, the painting he held out (CT_Parchment)
    /// is put away if it hangs where his hand was, and given back when he is home.
    ///
    /// ALL THREE LINES ARE PLACEHOLDERS, written by the build, not by the writer. Serena: replace them here, and the hint
    /// texts in CT_FrameQuest (TitleFound, TitleCupFirst, TitleVincentComing, LineThenHeAsks).
    /// Lengths in the layout's metres (x right, y down the street) are turned into the world by CT_Layout.World.
    /// </summary>
    public class CT_Coffee : MonoBehaviour
    {
        // ---- PLACEHOLDER LINES (for Serena to replace) -------------------------------------------------------------
        public const string LineCoffee = "You have earned a cup. Sit a moment — the coffee here is worth the walk."; // PLACEHOLDER
        public const string LineDrink = "Good, is it not. I painted half this terrace waiting on one of those.";    // PLACEHOLDER
        // the invitation: no place and no year in it (he is in Arles, September 1888). The way on is the plate's (TitleFinish)
        public const string LineBack = "Take your time. And when you are ready — there is a sky I would rather show you than paint. Will you come and look at it with me?"; // PLACEHOLDER
        public static readonly string[] PlaceholderLines = { LineCoffee, LineDrink, LineBack };
        // -------------------------------------------------------------------------------------------------------------

        public const string CupPrefabName = "CT_Cup";      // Assets/CafeTerrace/Resources
        /// <summary>The table he sets it on: on the cobbles, 0.81 world m high, 0.35 world m from the terrace's edge, so no
        /// floor the player can stand on is within the rig's 0.55 m climb of its top (Tables 06 to 08 are 0.675 m above the
        /// terrace beside them, only 0.075 m over the 0.60 m the rig is stopped at); and nobody sits at it.</summary>
        public const string TableName = "Table_09";

        [Tooltip("Layout metres (x right, y down the street): where he stands to set the cup down, on the street east of Table_09.")]
        public Vector2 standAt = new Vector2(-0.66f, 5.2f);
        [Tooltip("Layout metres from Table_09's centre: where the cup stands on its top, toward the street and the way the visitor comes.")]
        public Vector2 cupFromTable = new Vector2(0.17f, -0.08f);
        [Tooltip("Layout metres: his way from his easel to standAt, clear of Table_08 and the terrace; he comes back the same way.")]
        public Vector2[] way = { new Vector2(-0.35f, -0.6f), new Vector2(-0.35f, 4.6f) };
        [Tooltip("Seconds he turns to the table before the cup is down.")]
        public float setDownSeconds = 0.5f;
        [Tooltip("World metres: within this he turns to the visitor at the table, else to the cup.")]
        public float noticeDistance = 3.5f;
        [Tooltip("Degrees a second he turns at the table.")]
        public float turnDegPerSecond = 120f;

        public CT_CoffeeStep Now { get; private set; }
        public CT_Cup Cup { get; private set; }
        /// <summary>His walk now (one VG_Lead per leg); null before he sets off.</summary>
        public VG_Lead Walk { get; private set; }
        /// <summary>The top of Table_09's collider (world), and the centre of the table there.</summary>
        public Vector3 TableTop { get; private set; }
        public Vector3 StandAt { get; private set; }
        /// <summary>His way there (world), easel to table.</summary>
        public Vector3[] Way { get; private set; }
        /// <summary>Away from his easel for the coffee: on his way there, at the table, or on his way back.</summary>
        public bool VincentAway => Now == CT_CoffeeStep.Walking || Now == CT_CoffeeStep.SettingDown || Now == CT_CoffeeStep.AtTable || Now == CT_CoffeeStep.WalkingBack;
        /// <summary>The visitor pressed Finish and the ask waits, and why (None: it does not wait).</summary>
        public CT_FinishWait FinishWait { get; private set; }
        /// <summary>The exit flow whose ask this delays (null: none yet, or none in this scene).</summary>
        public VG_ExitFlow Gated { get; private set; }
        /// <summary>Charlyne's own walk has him (CT_ExitTrigger.VincentLeft: her Follow, or the room's shared walk when another
        /// player followed him, CafeLink): the coffee lets him go and moves him no more.</summary>
        public bool TakenByExit => takenByExit != null && takenByExit();
        /// <summary>The visitor has pressed Finish (Charlyne's own Over, before this delays it).</summary>
        public bool FinishPressed => finished != null && finished();
        public string LastLine { get; private set; }
        public int LinesGiven { get; private set; }
        public float Clock { get; private set; }
        /// <summary>Off: whoever owns it calls Step (the checks).</summary>
        public bool AutoStep { get; set; } = true;
        /// <summary>The painting he holds out (CT_Parchment, CT_FrameBootstrap): it hangs where his hand is, so while he is
        /// away for the coffee it is put away whenever it is at that place (not in a hand, not on its way back), and given
        /// back when he is home. Null: none.</summary>
        public CT_Parchment Parchment { get; set; }
        /// <summary>The painting is put away now because he is away.</summary>
        public bool ParchmentPutAway => parchmentHidden;
        /// <summary>The visitor's head; null: the main camera's. Also the cup's.</summary>
        public Transform Head { get => head; set { head = value; if (Cup != null) Cup.Head = value; } }

        public event Action<CT_CoffeeStep> StepEntered;

        CT_Bootstrap cafe;
        CT_FrameQuest quest;
        CT_FrameVoice voice;
        CT_FrameSounds sounds;
        Transform figure;
        Animator animator;
        Behaviour alive;
        bool aliveWas, plantLineStarted, offerGiven, drinkLineGiven;
        float settingT, nextLook;
        Transform head;
        bool parchmentHidden;
        Vector3 homePosition; Quaternion homeRotation; Vector3 homeLocalPosition;
        Func<bool> finished, takenByExit;

        /// <summary>Adds the coffee under `parent`: the cup from Resources (out of the world until it is set down), and
        /// its place on Table_09. Null, with nothing spawned, when the prefab, the table or Vincent's figure is missing.</summary>
        public static CT_Coffee Spawn(CT_Bootstrap cafe, CT_FrameQuest quest, CT_FrameVoice voice, CT_FrameSounds sounds, Transform parent)
        {
            var prefab = Resources.Load<GameObject>(CupPrefabName);
            if (prefab == null) { Debug.LogWarning($"[CT] No Resources/{CupPrefabName}: the coffee is left out.", parent); return null; }
            var table = cafe.World != null ? cafe.World.Find("CT_Tables/Colliders/" + TableName) : null;
            var box = table != null ? table.GetComponent<BoxCollider>() : null;
            if (box == null) { Debug.LogWarning($"[CT] No {TableName} collider under CT_Tables: the coffee is left out.", parent); return null; }
            var figure = cafe.Vincent != null ? cafe.Vincent.transform.Find("Figure") : null;
            if (figure == null) { Debug.LogWarning("[CT] No Vincent Figure: the coffee is left out.", parent); return null; }

            var go = new GameObject("CT_Coffee");
            go.transform.SetParent(parent, false);
            var coffee = go.AddComponent<CT_Coffee>();
            coffee.Bind(cafe, quest, voice, sounds, box, figure, prefab);
            return coffee;
        }

        void Bind(CT_Bootstrap cafe, CT_FrameQuest quest, CT_FrameVoice voice, CT_FrameSounds sounds, BoxCollider table, Transform figure, GameObject prefab)
        {
            this.cafe = cafe; this.quest = quest; this.voice = voice; this.sounds = sounds; this.figure = figure;
            animator = figure.GetComponentInChildren<Animator>();
            alive = cafe.Vincent.GetComponent<VincentAlive>();
            // his stance without VincentAlive's turn and breath: the root's heading, the Figure's own place under it
            homePosition = figure.position; homeRotation = figure.parent != null ? figure.parent.rotation : figure.rotation;
            homeLocalPosition = figure.localPosition;

            var l = cafe.layout;
            // the collider is an upright box the table's size (CT_Setup.BuildPrefabs): its top face is the table's top
            TableTop = table.transform.TransformPoint(table.center + Vector3.up * table.size.y * 0.5f);
            var cupAt = TableTop + CT_Layout.ToUnity(cupFromTable.x, cupFromTable.y) * l.worldScale;
            StandAt = l.World(standAt.x, standAt.y, 0f) + Vector3.up * homePosition.y;
            Way = way.Select(p => l.World(p.x, p.y) + Vector3.up * homePosition.y).Concat(new[] { StandAt }).ToArray();

            var cupObject = Instantiate(prefab, transform);
            cupObject.name = CupPrefabName;
            Cup = cupObject.AddComponent<CT_Cup>();
            Cup.Bind(l.rigScale, new Pose(new Vector3(cupAt.x, TableTop.y, cupAt.z), Quaternion.Euler(0f, homeRotation.eulerAngles.y, 0f)));
            Cup.Head = head;
            Cup.Sipped += Sipped;
            Cup.BackHome += () => { if (this.sounds != null) this.sounds.SetDown(Cup.Home.position); };

            if (quest != null) quest.StepEntered += (s, _) => { if (s == CT_FrameStep.NightWithoutBlack) Begin(); };
            if (voice != null) voice.LineStarted += Started;
        }

        /// <summary>The frame is planted right: he will offer the coffee once he has said his line for it. Once.</summary>
        public void Begin()
        {
            if (Now != CT_CoffeeStep.Waiting) return;
            Enter(CT_CoffeeStep.Offering);
            if (voice == null) SetOff();   // no channel to speak on: straight to the table
        }

        void Started(string text, float _)
        {
            if (text == CT_FrameQuest.LinePlantedRight) plantLineStarted = true;
            if (text == LineCoffee && Now == CT_CoffeeStep.Offering) SetOff();
        }

        void Sipped()
        {
            if (sounds != null && Cup.Rim != null) sounds.Sip(Cup.Rim.position);
            if (drinkLineGiven) return;
            drinkLineGiven = true;
            Say(LineDrink);
        }

        /// <summary>Delays her flow's ask (see the class summary). Once per flow, after her Start has set its Over. `taken`:
        /// her own walk has Vincent (TakenByExit); the checks give a stand-in.</summary>
        public void Gate(VG_ExitFlow flow, Func<bool> taken = null)
        {
            if (taken != null) takenByExit = taken;
            if (flow == null || flow == Gated || flow.Over == null) return;
            Gated = flow;
            var over = flow.Over;
            finished = over;
            flow.Over = () => over() && !Holds;
            // 2026-12-10: no longer hidden while the cup is in a hand (was: MenuOpen also true while Choosing and Cup.Held)
        }

        /// <summary>What delays the ask: the cup in a hand, or Vincent away for the coffee.</summary>
        public bool Holds => VincentAway && !AskedAtTable;   // 2026-12-10: was (Cup.Held) || VincentAway: the cup in a hand no longer holds it
        /// <summary>The visitor took the cup at the table: that is the drink. He asked there (LineBack) and the card opened
        /// (CT_ExitTrigger.OfferWayOn). He does not walk back to his easel.</summary>
        public bool AskedAtTable { get; private set; }

        void Update() { if (AutoStep) Step(Time.deltaTime); }

        public void Step(float dt)
        {
            Clock += dt;
            if (Gated == null && Application.isPlaying && Clock >= nextLook)
            {
                nextLook = Clock + 1f;   // looked for once a second until her Start has made the flow
                var exit = FindAnyObjectByType<CT_ExitTrigger>();
                if (exit != null && exit.Ready) { Gate(exit.Flow); takenByExit = () => exit != null && exit.VincentLeft; }
            }

            if (TakenByExit && Now != CT_CoffeeStep.Home && Now != CT_CoffeeStep.Cancelled)
            {
                Drop(Walk); Walk = null;   // her walk has his Figure now; VincentAlive stays off, as she left it
                Enter(CT_CoffeeStep.Cancelled);
            }
            // finished before he set off (or before the frame was planted right): no coffee, he stays at his easel
            if (FinishPressed && (Now == CT_CoffeeStep.Waiting || Now == CT_CoffeeStep.Offering)) Enter(CT_CoffeeStep.Cancelled);
            // finished while he is out for it: he comes back at once (her ask waits for him, and says so: FinishWait)
            if (FinishPressed && !AskedAtTable && (Now == CT_CoffeeStep.Walking || Now == CT_CoffeeStep.SettingDown || Now == CT_CoffeeStep.AtTable)) GoBack();

            switch (Now)
            {
                case CT_CoffeeStep.Offering:
                    if (!offerGiven && plantLineStarted && !voice.Speaking && voice.QueuedCount == 0 && voice.Waiting == null)
                    {
                        offerGiven = true;
                        Say(LineCoffee);   // he sets off as it starts (Started)
                    }
                    break;
                case CT_CoffeeStep.Walking:
                    Walk.Step(dt);
                    if (Walk.State == VG_LeadState.Arrived) { settingT = 0f; Enter(CT_CoffeeStep.SettingDown); }
                    break;
                case CT_CoffeeStep.SettingDown:
                    settingT += dt;
                    TurnTo(Cup.Home.position, dt);
                    if (settingT >= setDownSeconds)
                    {
                        Cup.Serve();
                        if (sounds != null) sounds.SetDown(Cup.Home.position);
                        Enter(CT_CoffeeStep.AtTable);
                    }
                    break;
                case CT_CoffeeStep.AtTable:
                    var head = HeadNow();
                    bool near = head != null && Flat(head.position - figure.position) <= noticeDistance;
                    TurnTo(near ? head.position : Cup.Home.position, dt);
                    // 2026-12-10: TAKING THE CUP IS THE DRINK. He asks here, at the table, and the card opens at once; no sip, no
                    // putting it down, no walk back to his easel (was: Sips > 0 && !Cup.Held -> GoBack, and the ask at home)
                    if (!AskedAtTable && !FinishPressed && Cup.Held)
                    {
                        AskedAtTable = true;
                        Say(LineBack);
                        var exit = Gated != null ? Gated.GetComponent<CT_ExitTrigger>() : null;
                        if (exit != null) exit.OfferWayOn();
                    }
                    break;
                case CT_CoffeeStep.WalkingBack:
                    Walk.Step(dt);
                    if (Walk.State == VG_LeadState.Arrived) Arrived();
                    break;
            }

            KeepParchment();

            bool waiting = FinishPressed && Gated != null && Gated.Now == VG_ExitFlow.Beat.Waiting && Holds;
            FinishWait = !waiting ? CT_FinishWait.None : CT_FinishWait.VincentComing;   // 2026-12-10: never CupInHand ("Put the cup down first")
            if (quest != null) quest.FinishWait = FinishWait;
        }

        void Enter(CT_CoffeeStep s)
        {
            Now = s;
            Debug.Log($"[CT] coffee {s} t={Clock:F1}");
            StepEntered?.Invoke(s);
        }

        void Say(string line)
        {
            LastLine = line; LinesGiven++;
            if (voice != null) voice.Story(line);
        }

        void KeepParchment()
        {
            if (Parchment == null) return;
            if (VincentAway && Parchment.Offered && Parchment.AtHome && !Parchment.Held && Parchment.gameObject.activeSelf)
            {
                Parchment.gameObject.SetActive(false);
                parchmentHidden = true;
            }
            else if (!VincentAway && parchmentHidden)
            {
                Parchment.gameObject.SetActive(true);
                parchmentHidden = false;
            }
        }

        /// <summary>His offer line has started (or there is no voice): he sets off for the table.</summary>
        void SetOff()
        {
            if (Now != CT_CoffeeStep.Offering) return;
            if (alive != null) { aliveWas = alive.enabled; alive.enabled = false; }   // it turns the Figure every frame
            figure.localScale = Vector3.one;
            Walk = Leg(Way);
            Enter(CT_CoffeeStep.Walking);
        }

        /// <summary>Back to his easel, from wherever he is on the way there or at the table, the same way back.</summary>
        void GoBack()
        {
            // the points of his way he has passed, last first; at the table the last is where he stands, so it is left out
            int passed = Now == CT_CoffeeStep.Walking && Walk != null ? Mathf.Clamp(Walk.NextWaypoint, 0, Way.Length) : Way.Length;
            var back = Way.Take(passed).Reverse().ToList();
            if (passed == Way.Length) back.RemoveAt(0);
            back.Add(homePosition);
            Walk = Leg(back.ToArray());
            Enter(CT_CoffeeStep.WalkingBack);
        }

        void Arrived()
        {
            figure.localPosition = homeLocalPosition; figure.localRotation = Quaternion.identity; figure.localScale = Vector3.one;
            Drop(Walk); Walk = null;
            if (alive != null && aliveWas) alive.enabled = true;
            Enter(CT_CoffeeStep.Home);
            if (!FinishPressed && Cup.Sips > 0) Say(LineBack);   // the invitation; the plate names her Finish plate
        }

        /// <summary>One leg of his walk: a new VG_Lead on this object for his Figure, as CT_ExitTrigger makes hers.</summary>
        VG_Lead Leg(Vector3[] path)
        {
            Drop(Walk);
            var lead = gameObject.AddComponent<VG_Lead>();
            lead.body = figure;
            lead.animator = animator;
            lead.speed = VG_BedroomExit.Stride * (animator != null ? animator.transform.lossyScale.x : 1f);
            float street = homePosition.y;
            lead.GroundHeight = (x, z) => street;
            lead.path = path;
            lead.Begin();
            return lead;
        }

        static void Drop(VG_Lead lead)
        {
            if (lead == null) return;
            if (Application.isPlaying) Destroy(lead); else DestroyImmediate(lead);
        }

        void TurnTo(Vector3 target, float dt)
        {
            Vector3 to = target - figure.position; to.y = 0f;
            if (to.sqrMagnitude < 1e-6f) return;
            figure.rotation = Quaternion.RotateTowards(figure.rotation, Quaternion.LookRotation(to), turnDegPerSecond * Mathf.Max(0f, dt));
        }

        Transform HeadNow() => head != null ? head : Camera.main != null ? Camera.main.transform : null;
        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        /// <summary>Where his Figure stood before the coffee (world): where he comes back to.</summary>
        public Vector3 HomePosition => homePosition;
    }
}
