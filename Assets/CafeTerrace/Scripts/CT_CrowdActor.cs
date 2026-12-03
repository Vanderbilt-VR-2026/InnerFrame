using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace InnerFrame.CafeTerrace
{
    public sealed class CT_CrowdActor : MonoBehaviour
    {
        public Animator animator;
        public AnimationClip motion, arrivalIdle;
        public float phase;
        public float walkDistance = 1.65f;
        public bool plantSeatedFeet;
        public Vector2 ankleHeights;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        float travelled;

        void Start()
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create(name);
            mixer = AnimationMixerPlayable.Create(graph, arrivalIdle ? 2 : 1);
            var primary = AnimationClipPlayable.Create(graph, motion);
            primary.SetTime(phase * motion.length);
            primary.SetSpeed(arrivalIdle ? .60 : 1);
            graph.Connect(primary, 0, mixer, 0);
            mixer.SetInputWeight(0, 1);
            if (arrivalIdle)
                graph.Connect(AnimationClipPlayable.Create(graph, arrivalIdle), 0, mixer, 1);
            AnimationPlayableOutput.Create(graph, name, animator).SetSourcePlayable(mixer);
            graph.Play();
        }

        void Update()
        {
            if (!arrivalIdle || travelled >= walkDistance || !graph.IsValid()) return;
            float remaining = walkDistance - travelled;
            float weight = Mathf.Clamp01(remaining / .22f);
            float speed = Mathf.Max(.25f, motion.averageSpeed.magnitude * animator.humanScale *
                animator.transform.localScale.x * .60f);
            float step = Mathf.Min(remaining, speed * Mathf.Max(.18f, weight) * Time.deltaTime);
            transform.localPosition += transform.localRotation * Vector3.forward * step;
            travelled += step;
            weight = Mathf.Clamp01((walkDistance - travelled) / .22f);
            mixer.SetInputWeight(0, weight);
            mixer.SetInputWeight(1, 1 - weight);
        }

        void LateUpdate() => PlaceSeatedFeet();

        public void PlaceSeatedFeet()
        {
            if (!plantSeatedFeet) return;
            PlantFoot(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, ankleHeights.x);
            PlantFoot(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, ankleHeights.y);
        }

        // Retarget only the leg chain. Keep the pelvis on the chair and the original sole orientation.
        void PlantFoot(HumanBodyBones thighBone, HumanBodyBones shinBone, HumanBodyBones footBone, float height)
        {
            var thigh = animator.GetBoneTransform(thighBone);
            var shin = animator.GetBoneTransform(shinBone);
            var foot = animator.GetBoneTransform(footBone);
            var target = transform.InverseTransformPoint(foot.position);
            target.y = height;
            var reach = transform.TransformPoint(target) - thigh.position;
            var along = reach.normalized;
            var bend = Vector3.ProjectOnPlane(shin.position - thigh.position, along).normalized;
            float upper = Vector3.Distance(thigh.position, shin.position);
            float lower = Vector3.Distance(shin.position, foot.position);
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(upper-lower)+.0001f, upper+lower-.0001f);
            float projection = (upper*upper - lower*lower + distance*distance) / (2f*distance);
            var knee = thigh.position + along*projection + bend*Mathf.Sqrt(Mathf.Max(0,upper*upper-projection*projection));
            var ankle = thigh.position + along*distance;
            var orientation = foot.rotation;
            thigh.rotation = Quaternion.FromToRotation(shin.position-thigh.position, knee-thigh.position)*thigh.rotation;
            shin.rotation = Quaternion.FromToRotation(foot.position-shin.position, ankle-shin.position)*shin.rotation;
            foot.rotation = orientation;
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
