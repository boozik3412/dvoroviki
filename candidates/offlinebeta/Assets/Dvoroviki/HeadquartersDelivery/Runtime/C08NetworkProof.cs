#nullable enable
#if UNITY_STANDALONE_WIN && DV_C08_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.HeadquartersDelivery.Client
{
    // Two separate actual Players use their own controls and normal possession login.
    // Only loss of one reply is a labeled fixture; no auth/profile/XP/unlock injection.
    public sealed class C08NetworkProof:MonoBehaviour
    {
        private const string Root="X:/DvorovikiBuilds/dv-playable-c08-20261029/resume04";
        private string mode="",output="";private R1Launcher launcher=null!;private HeadquartersDeliveryRoot owner=null!;
        private readonly List<string> checks=new List<string>(),errors=new List<string>();private R1Panel Panel=>launcher.Panel!;
        private string Shared=>Root+"/artifacts/"+(Path.GetFileName(output).StartsWith("player_verified",StringComparison.Ordinal)?"network-control-verified":Path.GetFileName(output).StartsWith("player_final",StringComparison.Ordinal)?"network-control-final":"network-control");
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]private static void Requested()
        {
            var args=Environment.GetCommandLineArgs();string? mode=args.FirstOrDefault(x=>x.StartsWith("--c08-network=",StringComparison.Ordinal));if(mode==null)return;
            string output=args.First(x=>x.StartsWith("--c08-output=",StringComparison.Ordinal)).Substring(13);
            if(!Application.dataPath.Replace('\\','/').StartsWith(Root+"/artifacts/",StringComparison.Ordinal)||!Path.GetFullPath(output).Replace('\\','/').StartsWith(Root+"/artifacts/player",StringComparison.Ordinal)||Directory.Exists(output)||!args.Contains("--c08-proof-network"))throw new IOException("Owned network proof only");
            var go=new GameObject("C08NetworkUiProof");DontDestroyOnLoad(go);var driver=go.AddComponent<C08NetworkProof>();driver.output=output;driver.mode=mode.Substring(14);Directory.CreateDirectory(output);driver.StartCoroutine(driver.Guard());
        }
        private void Need(bool value,string name){checks.Add((value?"PASS ":"FAIL ")+name);if(!value)throw new InvalidOperationException(name);}
        private void Log(string text,string trace,LogType kind){if(kind==LogType.Error||kind==LogType.Exception||kind==LogType.Assert)errors.Add(text);}
        private IEnumerator Guard()
        {
            Application.logMessageReceived+=Log;var stack=new Stack<IEnumerator>();stack.Push(Route());while(stack.Count>0){object? value=null;bool next;try{next=stack.Peek().MoveNext();if(next)value=stack.Peek().Current;}catch(Exception error){errors.Add(error.GetType().Name+": "+error.Message);break;}if(!next){stack.Pop();continue;}if(value is IEnumerator nested)stack.Push(nested);else yield return value;}
            Application.logMessageReceived-=Log;File.WriteAllText(output+"/proof.json",JsonUtility.ToJson(new Result{state=errors.Count==0?"PASS_ACTUAL_UNITY_HTTP_WS_PG_LOCAL_TEST":"FAIL",mode=mode,checks=checks.ToArray(),errors=errors.ToArray()},true));Application.Quit(errors.Count==0?0:1);
        }
        private static IEnumerator Until(Func<bool> ready,float seconds=40){float end=Time.realtimeSinceStartup+seconds;while(!ready()){if(Time.realtimeSinceStartup>end)throw new TimeoutException("Expected user-visible condition");yield return null;}}
        private void Click(string name)
        {
            Button button=Panel.GetComponentsInChildren<Button>(false).Single(x=>x.name==name);if(!button.IsInteractable())throw new InvalidOperationException("Disabled "+name);
            var scroll=button.GetComponentInParent<ScrollRect>();if(scroll!=null){Canvas.ForceUpdateCanvases();float top=-scroll.content.InverseTransformPoint(button.transform.position).y;scroll.content.anchoredPosition=new Vector2(0,Mathf.Clamp(top-8,0,Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height)));}button.onClick.Invoke();
        }
        private bool Has(string name)=>Panel.GetComponentsInChildren<Button>(false).Any(x=>x.name==name&&x.IsInteractable());
        private IEnumerator Idle(){yield return Until(()=>!Panel.Busy);yield return null;}
        private void HqClick(string name){var b=owner.GetComponentsInChildren<Button>(false).Single(x=>x.name==name);if(!b.IsInteractable())throw new InvalidOperationException(name);b.onClick.Invoke();}
        private IEnumerator Page(string page){if(Panel.IsOpen){Click("Back");yield return Idle();}HqClick("TeamButton");yield return null;Click(page);yield return Idle();}
        private static string Hash(string value){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").ToLowerInvariant();}
        private R1LocalProfile Local()=>new R1LocalProfile(Path.Combine(Application.persistentDataPath,"R1-v1","C08-local",new DirectoryInfo(owner.SaveRoot!).Name),"A");
        private IEnumerator Route()
        {
            Need(new[]{"leader","peer","restore"}.Contains(mode),"known_role");Directory.CreateDirectory(Shared);
            yield return Until(()=>{owner=FindFirstObjectByType<HeadquartersDeliveryRoot>();return owner!=null&&owner.IsConfigured;});launcher=owner.GetComponent<R1Launcher>();yield return null;
            var reveal=owner.GetComponentsInChildren<Button>(true).Single(x=>x.name=="Reveal");if(reveal.gameObject.activeInHierarchy)reveal.onClick.Invoke();yield return null;
            HqClick("Route1");yield return null;Click("NetworkArenas");yield return null;Click(Has("Connect")?"Connect":"RefreshNetworkLogin");yield return Idle();Need(Panel.ServerProfile!=null,"normal_button_signed_login_no_auth_injection");
            if(mode=="restore")
            {
                var prior=JsonUtility.FromJson<NetworkState>(File.ReadAllText(Shared+"/state.json"));var probe=Panel.ObserveC01();Need(Hash(probe.ProfileKey)==prior.profileDigest,"same_network_profile_after_restart");Need(probe.PendingCount==1&&probe.PendingHash==prior.pendingHash,"exact_pending_bytes_survive_restart");
                Need(Local().StoryCompleted(prior.story)&&Local().PuzzleSolved(prior.puzzle),"offline_content_saved_with_network_identity");long xp=probe.Xp,sparks=probe.Sparks,revision=probe.Revision;
                yield return Page("Account");Click("ReconcileQueue");yield return Idle();probe=Panel.ObserveC01();Need(probe.PendingCount==0&&probe.Xp==xp&&probe.Sparks==sparks&&probe.Revision==revision,"lost_reply_ack_no_duplicate_award");Click("ReconcileQueue");yield return Idle();probe=Panel.ObserveC01();Need(probe.PendingCount==0&&probe.Xp==xp&&probe.Sparks==sparks&&probe.Revision==revision,"repeat_reconcile_no_award");yield return Capture("08-recovered-queue");Click("Back");yield break;
            }
            foreach(string game in new[]{"chalk","automatics"})
            {
                string path=Shared+"/"+game+"-room.txt";
                if(mode=="peer"){yield return Until(()=>File.Exists(path),180);string room=File.ReadAllText(path);Need(System.Text.RegularExpressions.Regex.IsMatch(room,"^[A-Za-z0-9_-]{4,16}$"),"bounded_room_code");Panel.GetComponentsInChildren<InputField>(false).Single(x=>x.name=="RoomCode").text=room;}
                Click(game=="chalk"?"JoinChalk":"JoinAutomatics");yield return Idle();yield return Until(()=>Panel.Match?.Projection.Current!=null);
                if(mode=="leader")File.WriteAllText(path,Local().RestoreMatch()!.room_code);
                if(game=="automatics"){yield return Until(()=>Has("AutoSubmit"));Click("AutoSubmit");yield return Idle();}
                yield return Until(()=>Has("Ready"),180);Click("Ready");yield return Idle();yield return Until(()=>Panel.Match!.Projection.Current?.state=="running"||Panel.Match.Projection.IsTerminal,180);Need(Panel.Match!.Projection.Current?.state=="running",game+"_actually_started_not_cancelled");yield return Capture(game+"-running");
                float deadline=Time.realtimeSinceStartup+240;long previous=-1;
                while(!Panel.Match!.Projection.IsTerminal)
                {
                    if(Time.realtimeSinceStartup>deadline)throw new TimeoutException(game+" terminal");var state=Panel.Match.Projection.Current;
                    if(game=="chalk"&&state?.chalk!=null&&!Panel.Busy&&!Panel.Match.CommandPending&&state.state=="running"&&state.chalk.current_seat==state.self_seat&&state.revision>previous){int cell=Array.FindIndex(state.chalk.board,x=>x=="empty");Need(cell>=0,"legal_authoritative_cell");previous=state.revision;Click("Cell"+cell);yield return null;Click("ConfirmNetworkMove");}
                    yield return null;
                }
                yield return Until(()=>Has("NetworkAgain")&&!Panel.Match!.CommandPending);var terminal=Panel.Match.Projection.Current!;Need(terminal.result!=null&&new[]{"win","loss","draw"}.Contains(terminal.result.outcome),game+"_completed_played_result_not_cancellation");Need(!Panel.Match.CommandPending,game+"_commands_acknowledged");if(game=="automatics")Need(terminal.automatics!=null&&terminal.automatics.tick>0&&terminal.automatics.robots.Length==2,"automatics_server_ticks_and_two_robot_states");yield return Capture(game+"-result");Click("NetworkAgain");yield return Idle();
            }
            if(mode=="peer"){Need(errors.Count==0,"peer_no_runtime_errors");yield break;}
            yield return Page("Account");Click("ControlledReplyLoss");yield return null;yield return Page("Stories");Click("ContentMode");yield return null;
            var networkStory=Panel.Catalogue.Stories[0];yield return ReadStory(networkStory.Id,0);Need(Panel.ObserveC01().PendingCount==1&&Panel.ObserveC01().ControlledLossInjected,"server_commit_reply_loss_pending");
            Need(Panel.GetComponentsInChildren<Text>(false).Any(x=>x.text.Contains("ждёт подтверждения")),"pending_completion_notice_visible");
            var pending=Panel.ObserveC01();File.WriteAllText(Shared+"/REQUEST_STOP","stop own API after this checkpoint");yield return Until(()=>File.Exists(Shared+"/BACKEND_DOWN"),180);
            yield return Page("Stories");Click("ContentMode");yield return null;var offlineStory=Panel.Catalogue.Stories[1];yield return ReadStory(offlineStory.Id,0);Need(Panel.GetComponentsInChildren<Text>(false).Any(x=>x.text.Contains("Отметка сохранена локально. Серверная награда не начислялась.")),"offline_completion_notice_visible");yield return Capture("06-offline-story-result");
            yield return Page("Puzzles");var puzzle=Panel.Catalogue.Puzzles.First(p=>p.Sequence!=null);Click(puzzle.Id);yield return Idle();var left=puzzle.Sequence!.Cards.Select(x=>x.Id).ToList();var ordered=new List<string>();while(left.Count>0){string next=left.First(id=>!puzzle.Sequence.Precedence.Any(p=>p.After==id&&!ordered.Contains(p.Before)));left.Remove(next);ordered.Add(next);Click("Sequence"+next);}Click("CheckPuzzle");yield return Idle();yield return Capture("07-offline-puzzle-result");
            var after=Panel.ObserveC01();Need(after.ProfileKey==pending.ProfileKey&&after.PendingHash==pending.PendingHash&&after.PendingCount==1,"offline_route_preserves_identity_and_pending_bytes");Need(after.Xp==pending.Xp&&after.Sparks==pending.Sparks,"offline_read_solve_no_server_rewards");
            File.WriteAllText(Shared+"/state.json",JsonUtility.ToJson(new NetworkState{profileDigest=Hash(after.ProfileKey),pendingHash=after.PendingHash,story=offlineStory.Id,puzzle=puzzle.Id},true));Click("Back");Need(errors.Count==0,"leader_no_runtime_errors");
        }
        private IEnumerator ReadStory(string id,int variant){var story=Panel.Catalogue.Stories.Single(x=>x.Id==id);Click(id+"-"+variant);yield return Idle();for(int n=0;n<story.Presentations[variant].Pages.Count;n++)Click("StoryNext");Click("Answer"+story.Presentations[variant].FactualOptions.First(x=>x.Correct).Id);Click("StoryPersonal");Click("SkipReflection");yield return Idle();Need(Panel.CurrentPage=="story-result","story_complete_via_UI");}
        private IEnumerator Capture(string name){yield return null;yield return new WaitForEndOfFrame();var image=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);image.Apply();File.WriteAllBytes(output+"/"+name+".png",image.EncodeToPNG());Destroy(image);}
        [Serializable]private sealed class NetworkState{public string profileDigest="",pendingHash="",story="",puzzle="";}
        [Serializable]private sealed class Result{public string state="",mode="";public string[] checks=Array.Empty<string>(),errors=Array.Empty<string>();}
    }
}
#endif
