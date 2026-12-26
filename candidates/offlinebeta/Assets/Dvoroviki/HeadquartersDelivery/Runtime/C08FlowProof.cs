#nullable enable
#if UNITY_STANDALONE_WIN && DV_C08_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.ImpulseRuntime;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.StoriesPuzzles.Client;
using Dvoroviki.Arenas.ChalkDuel;
using Dvoroviki.ChalkDuel;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
namespace Dvoroviki.HeadquartersDelivery.Client
{
    // User controls only; fresh/reopened disposable namespace. No injected profile, XP, steps or auth.
    public sealed class C08FlowProof : MonoBehaviour
    {
        private HeadquartersDeliveryRoot owner=null!;private R1Launcher launcher=null!;
        private string output="",mode="";private readonly List<string> checks=new List<string>(),errors=new List<string>();
        private HeadquartersB0View Hq=>owner.View!;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            string[] args=Environment.GetCommandLineArgs();string option=args.FirstOrDefault(x=>x.StartsWith("--c08-flow=",StringComparison.Ordinal))??"";if(option.Length==0)return;
            string folder=args.First(x=>x.StartsWith("--c08-output=",StringComparison.Ordinal)).Substring(13);
            const string root="X:/DvorovikiBuilds/dv-playable-c08-20261029/resume04/";
            if(!Application.dataPath.Replace('\\','/').StartsWith(root,StringComparison.Ordinal)||!Path.GetFullPath(folder).Replace('\\','/').StartsWith(root+"artifacts/player",StringComparison.Ordinal)||Directory.Exists(folder)||!args.Any(x=>x.StartsWith("--mvp-proof-session=",StringComparison.Ordinal)))throw new IOException("Exact fresh isolated C08 proof only");
            var go=new GameObject("C08UserRouteProof");DontDestroyOnLoad(go);var driver=go.AddComponent<C08FlowProof>();driver.output=folder;driver.mode=option.Substring(11);Directory.CreateDirectory(folder);driver.StartCoroutine(driver.Guard());
        }
        private void Need(bool condition,string name){checks.Add((condition?"PASS ":"FAIL ")+name);if(!condition)throw new InvalidOperationException(name);}
        private IEnumerator Guard()
        {
            Application.logMessageReceived+=Log;var stack=new Stack<IEnumerator>();stack.Push(Route());
            while(stack.Count>0){object? value=null;bool next;try{next=stack.Peek().MoveNext();if(next)value=stack.Peek().Current;}catch(Exception e){errors.Add(e.GetType().Name+": "+e.Message);break;}if(!next){stack.Pop();continue;}if(value is IEnumerator nested)stack.Push(nested);else yield return value;}
            Application.logMessageReceived-=Log;File.WriteAllText(Path.Combine(output,"proof.json"),JsonUtility.ToJson(new Result{state=errors.Count==0?"PASS_ACTUAL_ORDINARY_UI_ISOLATED_NAMESPACE":"FAIL",mode=mode,checks=checks.ToArray(),errors=errors.ToArray()},true));Application.Quit(errors.Count==0?0:1);
        }
        private void Log(string text,string trace,LogType kind){if(kind==LogType.Error||kind==LogType.Exception||kind==LogType.Assert)errors.Add(text);}
        private static Button Find(GameObject root,string name)=>root.GetComponentsInChildren<Button>(false).Single(x=>x.name==name);
        private void Click(GameObject root,string name)
        {
            var b=Find(root,name);Need(b.interactable&&b.gameObject.activeInHierarchy,"available_"+name);
            var scroll=b.GetComponentInParent<ScrollRect>();if(scroll!=null){Canvas.ForceUpdateCanvases();float top=-scroll.content.InverseTransformPoint(b.transform.position).y;scroll.content.anchoredPosition=new Vector2(0,Mathf.Clamp(top-12,0,Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height)));}
            b.onClick.Invoke();
        }
        private IEnumerator Idle(){for(int n=0;n<300&&launcher.Panel?.Busy==true;n++)yield return null;Need(launcher.Panel?.Busy!=true,"operation_finished");yield return null;}
        private void Reveal(){var b=owner.GetComponentsInChildren<Button>(true).Single(x=>x.name=="Reveal");if(b.gameObject.activeInHierarchy&&b.interactable)b.onClick.Invoke();}
        private HeadquartersSnapshot Snapshot(SyntheticProfileSlot slot)
        {
            Need(HeadquartersB0Composition.TryBuildRules(owner.BaselineAsset!.bytes,out HeadquartersRules? rules,out _),"existing_rules");var provider=new SyntheticProfileProvider();var store=new HeadquartersLocalStore(owner.SaveRoot!,provider,new HeadquartersLocalCodec(provider,rules!));return store.Load(provider.Get(slot).ProfileId).Snapshot??throw new IOException("Missing snapshot");
        }
        private IEnumerator Route()
        {
            Screen.SetResolution(413,915,FullScreenMode.Windowed);yield return null;Screen.SetResolution(412,915,FullScreenMode.Windowed);yield return new WaitForSeconds(1);
            owner=UnityEngine.Object.FindFirstObjectByType<HeadquartersDeliveryRoot>();Need(owner!=null&&owner.IsConfigured,"normal_HQ_composed");launcher=owner.GetComponent<R1Launcher>();bool reopen=mode=="reopen";
            if(reopen){Need(Hq.CurrentProfileSlot==SyntheticProfileSlot.B,"selected_B_survived_restart");Click(owner.gameObject,"ProfileCard");Click(owner.gameObject,"Profile0");}
            Reveal();yield return null;var hero=owner.GetComponentInChildren<ImpulseNeutralPreviewBridge>(true);for(int i=0;i<180&&!hero.IsReady;i++)yield return null;
            Need(hero.IsReady&&Hq.LayoutFits,"existing_Impulse_visible_layout");Need(Find(owner.gameObject,"Route0").GetComponentInChildren<Text>().text=="Гулять","no_demo_walk_caption");yield return Capture("01-impulse-hq");
            if(!reopen){Need(Snapshot(SyntheticProfileSlot.A).CareEventCount==0,"fresh_care_zero");for(int action=0;action<4;action++){Click(owner.gameObject,"CareLauncher");Click(owner.gameObject,"Care"+action);yield return null;}}
            Need(Snapshot(SyntheticProfileSlot.A).CareEventCount==4,"four_care_saved_no_replay");Need(Snapshot(SyntheticProfileSlot.A).TotalXp==0&&Snapshot(SyntheticProfileSlot.A).WalletSparks==0,"no_synthetic_progress");
            Click(owner.gameObject,"MoreLauncher");Click(owner.gameObject,"Route2");yield return Idle();var panel=launcher.Panel!;Need(panel.CurrentPage=="stories","normal_HQ_story_route_current_catalog");var story=panel.Catalogue.Stories[0];
            if(!reopen){Click(panel.gameObject,story.Id+"-0");yield return Idle();yield return Capture("02-story");for(int page=0;page<story.Presentations[0].Pages.Count;page++)Click(panel.gameObject,"StoryNext");Click(panel.gameObject,"Answer"+story.Presentations[0].FactualOptions.First(x=>x.Correct).Id);Click(panel.gameObject,"StoryPersonal");Click(panel.gameObject,"SkipReflection");yield return Idle();Need(panel.CurrentPage=="story-result","local_story_completed");yield return Capture("03-story-result");}
            if(!reopen)Need(panel.GetComponentsInChildren<Text>(false).Any(x=>x.text.Contains("Отметка сохранена локально. Серверная награда не начислялась.")),"local_completion_notice_visible");
            var local=Local(panel);Need(local.StoryCompleted(story.Id),"story_durable");Click(panel.gameObject,"Back");yield return null;
            Click(owner.gameObject,"MoreLauncher");Click(owner.gameObject,"Route3");yield return Idle();Need(panel.CurrentPage=="puzzles","normal_HQ_puzzle_route");var puzzle=panel.Catalogue.Puzzles.First(p=>p.Sequence!=null);
            if(!reopen){Click(panel.gameObject,puzzle.Id);yield return Idle();var remaining=puzzle.Sequence!.Cards.Select(c=>c.Id).ToList();var ordered=new List<string>();while(remaining.Count>0){string next=remaining.First(id=>!puzzle.Sequence.Precedence.Any(pair=>pair.After==id&&!ordered.Contains(pair.Before)));ordered.Add(next);remaining.Remove(next);Click(panel.gameObject,"Sequence"+next);}Click(panel.gameObject,"CheckPuzzle");yield return Idle();yield return Capture("04-puzzle-result");}
            Need(Local(panel).PuzzleSolved(puzzle.Id),"typed_puzzle_durable");Click(panel.gameObject,"Back");yield return null;
            if(!reopen)
            {
                Click(owner.gameObject,"Route1");yield return Idle();Click(panel.gameObject,"LocalChalk");yield return null;var bridge=UnityEngine.Object.FindFirstObjectByType<StoriesPuzzlesDuelBridge>();for(int i=0;i<240&&!bridge.InDuel;i++)yield return null;
                var scene=SceneManager.GetSceneByPath(StoriesPuzzlesDuelBridge.ChalkScenePath);var duel=scene.GetRootGameObjects().Single(x=>x.name=="ChalkDuelTechnicalRoot").GetComponent<ChalkDuelPresenter>();for(int i=0;i<180&&!duel.IsInitialized;i++)yield return null;
                for(int turn=0;turn<40&&duel.Host.Session.Game.Outcome==GameOutcome.InProgress;turn++){while(duel.BotScheduled)yield return null;if(duel.Host.Session.Game.Outcome!=GameOutcome.InProgress)break;var cell=duel.View.Cells.First(x=>x.Button.interactable&&duel.Host.Session.Game.GetCell(x.Row,x.Column)==Mark.Empty);cell.Button.onClick.Invoke();duel.View.ConfirmButton.onClick.Invoke();yield return null;}
                Need(duel.Host.Session.Game.Outcome!=GameOutcome.InProgress,"local_training_finished");yield return Capture("05-training-result");duel.View.ExitButton.onClick.Invoke();for(int i=0;i<240&&bridge.InDuel;i++)yield return null;Need(owner.gameObject.activeInHierarchy,"returned_same_HQ");
            }
            Hq.ConfigureTextScale(1.5f);yield return null;Need(Hq.LayoutFits,"HQ150_layout");Click(owner.gameObject,"MoreLauncher");Click(owner.gameObject,"Route2");yield return Idle();yield return Capture("06-reading150");Click(panel.gameObject,"Back");Hq.ConfigureTextScale(1);yield return null;
            Click(owner.gameObject,"ProfileCard");Click(owner.gameObject,"Profile1");Reveal();yield return null;Need(Snapshot(SyntheticProfileSlot.B).CareEventCount==0,"sibling_care_isolated");Click(owner.gameObject,"MoreLauncher");Click(owner.gameObject,"Route2");yield return Idle();Need(!Local(panel).StoryCompleted(story.Id)&&!Local(panel).PuzzleSolved(puzzle.Id),"sibling_reading_puzzle_isolated");Click(panel.gameObject,"Back");yield return Capture("07-profile-B");Need(errors.Count==0,"no_runtime_errors");
        }
        private R1LocalProfile Local(R1Panel panel)
        {
            string suffix=new DirectoryInfo(owner.SaveRoot!).Name;return new R1LocalProfile(Path.Combine(Application.persistentDataPath,"R1-v1","C08-local",suffix),Hq.CurrentProfileSlot==SyntheticProfileSlot.A?"A":"B");
        }
        private IEnumerator Capture(string name){yield return null;yield return new WaitForEndOfFrame();var image=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);image.Apply();Need(image.GetPixels32().Any(c=>c.r>16||c.g>16||c.b>16),"nonblack_"+name);File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());Destroy(image);}
        [Serializable]private sealed class Result{public string state="",mode="";public string[] checks=Array.Empty<string>(),errors=Array.Empty<string>();}
    }
}
#endif
