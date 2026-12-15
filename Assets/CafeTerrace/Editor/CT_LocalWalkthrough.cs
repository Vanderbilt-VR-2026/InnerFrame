using System;
using System.IO;
using System.Linq;
using InnerFrame.CafeTerrace;
using InnerFrame.CafeTerrace.EditorTools;
using InnerFrame.Gallery;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
static class CT_LocalWalkthrough
{
    const string Dir = "Logs/CT_meeting/";
    static double next, until;
    static int stage;
    static SpeechToProxy first;
    static Vector3 before;
    static void Log(string s) => File.AppendAllText(Dir+"result.txt", s+"\n");
    static CT_LocalWalkthrough() { EditorApplication.update += Tick; }
    static void End(string result) { Log(result); SessionState.EraseBool("CTLocalRun"); EditorApplication.isPlaying = false; }
    static void Tick()
    {
        if(EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        try {
            if(!EditorApplication.isPlaying) {
                if(EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Dir+"run-local")) return;
                File.Delete(Dir+"run-local"); File.WriteAllText(Dir+"result.txt","Editor walkthrough, Gallery Enter callback\n");
                EditorSceneManager.OpenScene("Assets/Scenes/Gallery.unity"); SessionState.SetBool("CTLocalRun",true);
                EditorApplication.isPlaying = true; return;
            }
            if(!SessionState.GetBool("CTLocalRun",false)) return;
            var now=EditorApplication.timeSinceStartup;
            if(until == 0) { until=now+160; next=now+2; }
            if(now>until) { End("Timed out at stage "+stage+" in "+SceneManager.GetActiveScene().name); return; }
            if(now<next || SceneFader.IsFading) return;
            var scene=SceneManager.GetActiveScene().name; var eye=Camera.main;
            if(stage==0 && scene=="Gallery") { OpenPainting("CafeTerrace"); stage++; next=now+2; return; }
            if(stage==1 && scene=="CafeTerrace") {
                CT_Shots.CheckMeeting(); first=UnityEngine.Object.FindAnyObjectByType<CT_Bootstrap>().Vincent;
                var t=first.transform; var head=first.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head);
                Log("Free visit: one actor + rig, voice, UI, context. Body at "+t.position.ToString("F3")+" head at "+head.position.ToString("F3")+" viewport "+eye.WorldToViewportPoint(head.position).ToString("F3"));
                var vp=eye.WorldToViewportPoint(head.position);
                if(vp.z<=0 || vp.x<0 || vp.x>1 || vp.y<0 || vp.y>1) throw new Exception("Head outside arrival view");
                var cc=eye.GetComponentInParent<CharacterController>(); before=cc.transform.position;
                ScreenCapture.CaptureScreenshot(Path.GetFullPath(Dir+"arrival.png")); stage++; next=now+0.8; return;
            }
            if(stage==2) {
                var cc=eye.GetComponentInParent<CharacterController>(); var dir=first.transform.position-cc.transform.position;dir.y=0;
                if(dir.magnitude>2.0f) { cc.Move(dir.normalized*0.12f); return; }
                Log("Approach by CharacterController.Move: "+Vector3.Distance(cc.transform.position,before).ToString("F2")+" m");stage++;next=now+1;return;
            }
            if(stage==3) {
                var hint=first.GetComponentInChildren<VG_DialogueUI>().HintLine; Log("Nearby shared hint: "+hint);
                if(hint==null || !hint.Contains("ask Vincent")) throw new Exception("Missing idle hint");
                ScreenCapture.CaptureScreenshot(Path.GetFullPath(Dir+"near.png"));
                first.StartCoroutine(VincentVoice.Speak("The terrace glows against the blue sky.", c=>{
                    if(c==null) { Log("Local TTS unavailable");return; }
                    first.Say(c,"The terrace glows against the blue sky."); Log("Local TTS duration "+c.length+" s, AudioSource playing "+first.voice.isPlaying+", captions "+first.GetComponentInChildren<VG_DialogueUI>().IsSpeaking);
                }));stage++;next=now+6;return;
            }
            if(stage==4) { SceneFader.Instance.FadeToScene(PlayerMenu.Instance.BackScene);stage++;next=now+1;return; }
            if(stage==5 && scene=="Gallery") { if(first!=null)throw new Exception("First actor survived unload");Log("Gallery return destroyed first actor");OpenPainting("PaintedBedroom");stage++;next=now+1;return;}
            if(stage==6 && scene=="PaintedBedroom") {
                var nextScene=VG_StoryOrder.Load().NextReady(scene);
                if(nextScene!="CafeTerrace" || !VG_GoldLight.LoadWithFader(nextScene))throw new Exception("Guided loader rejected Café");
                Log("Started Bedroom story destination through gold exit load callback");stage++;next=now+2;return;
            }
            if(stage==7 && scene=="CafeTerrace") { CT_Shots.CheckMeeting();End("Second visit passed: one actor, standing rig, audio source, dialogue and named context."); }
        } catch(Exception ex) { End("FAIL "+ex); }
    }
    static void OpenPainting(string name)
    {
        UnityEngine.Object.FindObjectsByType<GalleryPainting>(FindObjectsSortMode.None).Single(p=>p.CanEnter && p.entrance.targetScene==name).Enter();
    }
}
