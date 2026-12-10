using System;
using System.Collections.Generic;
using UnityEngine;

namespace InnerFrame.Gallery
{
    /// <summary>Local visitor choice, retained across scenes for this play session.
    /// Progress is reported by completed story interactions, never by entering a scene.</summary>
    public static class GalleryExperience
    {
        public enum Mode { Free, Guided }
        public static Mode Selected { get; private set; }
        // The portrait is an optional introduction, never a fifth scene or a completed activity.
        public static bool PortraitSeen { get; private set; }
        internal static void FinishPortrait() => PortraitSeen = true;
        public static bool HasChosen { get; private set; }
        public static event Action Changed;
        // Only four stops. First completion order also gives the visitor's actual itinerary.
        static readonly List<string> completed = new List<string>();
        public static IReadOnlyList<string> CompletionOrder { get; } = completed.AsReadOnly();
        public static int CompletedCount => completed.Count;
        public static int StopCount
        {
            get
            {
                var order = VG_StoryOrder.Load();
                if (order == null) return 0;
                int count = 0;
                foreach (var stop in order.stops) if (stop.ready) count++;
                return count;
            }
        }
        public static bool AllComplete => CompletedCount > 0 && CompletedCount == StopCount && NextStop == null;
        public static int PaintedBlossoms { get; private set; }
        public static bool OffersGuidedExit => !HasChosen || Selected == Mode.Guided;
        /// <summary>The ending film has played by itself at the end of Almond Studio this session (Follow Vincent, or no
        /// mode chosen). Watching it from the Gallery's "Watch Vincent's story" doesn't count.</summary>
        public static bool EndingFilmSeen { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Selected = Mode.Free;
            HasChosen = false;
            PortraitSeen = false;
            EndingFilmSeen = false;
            completed.Clear();
            PaintedBlossoms = 0;
            Changed = null;
        }

        public static void Select(Mode mode) { Selected = mode; HasChosen = true; Changed?.Invoke(); }
        public static bool IsComplete(string scene) => completed.Contains(scene);
        public static void ReportStoryComplete(string scene, int paintedBlossoms = 0)
        {
            if (completed.Contains(scene)) return;
            var order = VG_StoryOrder.Load();
            if (order == null || !Array.Exists(order.stops, s => s.ready && s.scene == scene)) return;
            completed.Add(scene);
            if (scene == PaintingNames.AlmondStudio) PaintedBlossoms = Mathf.Max(0, paintedBlossoms);
            Changed?.Invoke();
        }
        public static string NextStop
        {
            get
            {
                var order = VG_StoryOrder.Load();
                if (order != null)
                    foreach (var stop in order.stops)
                        if (stop.ready && !completed.Contains(stop.scene)) return stop.scene;
                return null;
            }
        }
    }
}
