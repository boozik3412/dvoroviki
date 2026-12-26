using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Dvoroviki.ChalkDuel;

namespace Dvoroviki.R1;

public sealed record R1Connection(Guid ProfileId,Guid MatchId,string Id,string SessionHash);
public sealed partial class R1Engine
{
    public const string VarezhkaRules="varezhka-r1-1";
    private static bool Terminal(MatchData m)=>m.State is "settled" or "cancelled" or "interrupted";
    private static bool Blocked(World w,Guid a,Guid b)=>w.Blocks.Contains(a+"|"+b)||w.Blocks.Contains(b+"|"+a);
    private static string Alias(World w,Guid profile,string context)
    {
        byte[] hash=HMACSHA256.HashData(Encoding.UTF8.GetBytes(w.AliasSecret),Encoding.UTF8.GetBytes(profile+"|"+context));
        return "Гость-"+Convert.ToHexString(hash.AsSpan(0,6)).ToLowerInvariant();
    }
    private ApiReply MatchHttp(World w,SessionData session,PlayerData p,string method,string path,JsonObject b)
    {
        if(path=="/v1/matches"&&method=="POST")
        {
            wire.Validate("MatchJoin",b);
            return Command(w,p.Id,path,b,next=>
            {
                var player=next.Profiles[p.Id];Revision(player.Revision,b);string mode=Codec.String(b,"mode"),version=Codec.String(b,"rules_version");int capacity=(int)Codec.Long(b,"participants");
                if(mode=="automatics"&&!policy.OwnerApproved)throw new ApiFault("automatics_rules_required");
                if((mode is "chalk" or "automatics"&&capacity!=2)||version!=(mode=="chalk"?Game.RulesVersion:mode=="automatics"?ApprovedRules.Automatics:VarezhkaRules))throw new ApiFault("rules_version_unsupported");
                bool practice=b["practice"]?.GetValue<bool>()??false;
                foreach(var active in next.Matches.Values.Where(m=>!Terminal(m)).ToArray())Resolve(next,active);
                if(next.Matches.Values.Any(m=>!Terminal(m)&&m.Seats.Any(s=>s.ProfileId==p.Id)))throw new ApiFault("already_in_match");
                string? room=Codec.OptionalString(b,"room_code");
                var match=next.Matches.Values.FirstOrDefault(m=>m.Mode==mode&&m.Practice==practice&&m.Capacity==capacity&&m.State=="waiting"&&m.Seats.Count<capacity&&(room is null||m.RoomCode==room)&&m.Seats.All(s=>!Blocked(next,p.Id,s.ProfileId)));
                if(match is null&&room is not null)throw new ApiFault("room_unavailable",404);
                if(match is null)
                {
                    match=new MatchData{Id=Guid.CreateVersion7(),Mode=mode,RulesVersion=version,Practice=practice,Capacity=capacity,Created=Now,RoomCode=AuthCrypto.NewSecret()[..12],Anchor=Now};next.Matches.Add(match.Id,match);
                }
                match.Seats.Add(new SeatData{ProfileId=p.Id,Alias=Alias(next,p.Id,"match:"+match.Id),BoundHeroes=Squad(player),BoundActiveHero=player.ActiveHeroId});
                match.Revision++;if(match.Seats.Count==capacity)match.State="ready";player.Revision++;
                return new ApiReply(200,Codec.Obj(new{match_id=match.Id,state=match.State,revision=match.Revision,seat=match.Seats.Count-1,room_code=match.RoomCode,rules_version=match.RulesVersion}));
            });
        }
        string[] parts=path.Split('/',StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length is <3 or >4||!Guid.TryParse(parts[2],out Guid id)||!w.Matches.TryGetValue(id,out var m)||!m.Seats.Any(s=>s.ProfileId==p.Id))throw new ApiFault("not_found",404);
        Resolve(w,m);
        if(method=="GET"&&parts.Length==4&&parts[3]=="replay")
        {
            var replay=Codec.Obj(new{match_id=m.Id,rules_version=m.RulesVersion,state=m.State,ticks=m.TickReplay,moves=m.Moves,
                programs=Terminal(m)&&m.Mode=="automatics"?m.Seats.Select((s,n)=>new{seat=n,blueprint_sha256=s.BlueprintHash,blueprint=s.Blueprint}).Where(s=>s.blueprint is not null).ToArray():[]});
            replay["initial_state"]=m.Mode=="automatics"?Codec.Obj(new AutomaticsState()):null;replay["winner_seat"]=m.WinnerSeat;replay["result_reason"]=m.ResultReason;return new ApiReply(200,replay);
        }
        if(method=="GET"&&(parts.Length==3||parts[3]=="result"))return new ApiReply(200,MatchView(w,m,p.Id));
        if(method=="POST"&&parts.Length==4&&parts[3]=="connect-ticket")
        {
            wire.Validate("Empty",b);string token=AuthCrypto.NewSecret();
            string sessionHash=w.Sessions.Single(pair=>ReferenceEquals(pair.Value,session)).Key;
            var ticket=new ConnectData{ProfileId=p.Id,MatchId=id,SessionHash=sessionHash,Expires=Now.AddSeconds(30)};
            w.ConnectTickets[AuthCrypto.HashSecret(token)]=ticket;
            return new ApiReply(200,Codec.Obj(new{connect_ticket=token,expires_utc=Codec.Utc(ticket.Expires),match_id=id,protocol="dvoroviki.r1.v1"}));
        }
        throw new ApiFault("not_found",404);
    }
    private SessionData ConnectionAuth(World w,R1Connection c,bool requireCurrent=true)
    {
        if(!w.Sessions.TryGetValue(c.SessionHash,out var s)||s.Revoked||Now>=s.Expires||!w.Accounts.ContainsKey(s.AccountId)||Play(w,s).Id!=c.ProfileId)throw new ApiFault("session_revoked",401);
        if(!w.Matches.TryGetValue(c.MatchId,out var m)||!m.Seats.Any(s=>s.ProfileId==c.ProfileId&&(!requireCurrent||s.ConnectionId==c.Id)))throw new ApiFault("connection_replaced",401);
        return s;
    }
    public Task<R1Connection> Connect(JsonObject frame,string connectionId)
    {
        wire.Validate("ConnectFrame",frame);
        return store.Transact(w=>
        {
            string hash=AuthCrypto.HashSecret(Codec.String(frame,"connect_ticket"));
            if(!w.ConnectTickets.TryGetValue(hash,out var t)||t.Consumed||Now>=t.Expires)throw new ApiFault("connect_ticket_invalid",401);
            var connection=new R1Connection(t.ProfileId,t.MatchId,connectionId,t.SessionHash);ConnectionAuth(w,connection,false);
            var m=w.Matches[t.MatchId];Resolve(w,m);t.Consumed=true;var seat=m.Seats.Single(s=>s.ProfileId==t.ProfileId);
            seat.Connected=true;seat.Disconnected=null;seat.RoleUnavailable=false;seat.ConnectionId=connectionId;m.Revision++;
            if(m.State is "waiting" or "ready"&&m.Seats.Count==m.Capacity&&m.Seats.All(s=>s.Ready&&s.Connected))StartMatch(w,m);
            return connection;
        });
    }
    public Task Disconnect(R1Connection c)=>store.Transact(w=>
    {
        if(w.Matches.TryGetValue(c.MatchId,out var m)&&m.Seats.SingleOrDefault(s=>s.ProfileId==c.ProfileId) is SeatData seat&&seat.ConnectionId==c.Id)
        {seat.Connected=false;seat.Disconnected=Now;seat.ConnectionId="";m.Revision++;Resolve(w,m);}return true;
    });
    public Task RecoverConnections()=>store.Transact(w=>
    {
        foreach(var m in w.Matches.Values.Where(m=>!Terminal(m)))
        {
            if(m.Mode=="automatics"&&m.State=="running"){Settle(w,m,"server_restart",null,"interrupted");continue;}
            foreach(var seat in m.Seats.Where(s=>s.Connected)){seat.Connected=false;seat.ConnectionId="";seat.Disconnected=m.Anchor;m.Revision++;}
            Resolve(w,m);
        }
        return true;
    });
    public Task Tick()=>store.Transact(w=>{foreach(var m in w.Matches.Values.Where(m=>!Terminal(m)).ToArray())Resolve(w,m);return true;});
    public Task<JsonObject> ConnectionSnapshot(R1Connection c)=>store.Read(w=>{ConnectionAuth(w,c);return MatchView(w,w.Matches[c.MatchId],c.ProfileId);});
    public Task<Dictionary<string,JsonObject>> ConnectionSnapshots(R1Connection[] connections)=>store.Read(w=>
    {
        Dictionary<string,JsonObject> views=[];
        foreach(var c in connections)try{ConnectionAuth(w,c);views[c.Id]=MatchView(w,w.Matches[c.MatchId],c.ProfileId);}catch(ApiFault){} // Unauthorized recipient receives no projection.
        return views;
    });
    public Task<ApiReply> MatchCommand(R1Connection c,JsonObject b)
    {
        if(Codec.OptionalString(b,"contract_version") is "r1-wire-1.2.0" or "r1-wire-1.1.0")return store.Read(w=>
        {
            ConnectionAuth(w,c);if(Codec.Id(b,"match_id")!=c.MatchId)throw new ApiFault("forbidden",403);
            string key=c.ProfileId+"|"+Codec.Id(b,"command_id"),hash=Codec.CanonicalHash(Codec.Obj(new{route="ws:"+c.MatchId,body=b}));
            if(!w.Commands.TryGetValue(key,out var saved))throw new ApiFault("unsupported_wire_version");
            return saved.PayloadHash==hash?new ApiReply(saved.StatusCode,(JsonObject)saved.Body.DeepClone()):Codec.Error("duplicate_payload");
        }); // Replay-only migration seam: no new legacy command, mutation, timer or repricing.
        wire.Validate("MatchCommand",b);
        return store.Transact(w=>
        {
            ConnectionAuth(w,c);if(Codec.Id(b,"match_id")!=c.MatchId)throw new ApiFault("forbidden",403);
            Resolve(w,w.Matches[c.MatchId]); // Time-derived state persists even if this command is invalid/stale.
            return Command(w,c.ProfileId,"ws:"+c.MatchId,b,next=>
            {
                var m=next.Matches[c.MatchId];int index=m.Seats.FindIndex(s=>s.ProfileId==c.ProfileId);var seat=m.Seats[index];string action=Codec.String(b,"action");var payload=b["payload"]!.AsObject();
                if(Codec.Long(b,"expected_revision")!=m.Revision)return Codec.Error("stale_revision",409,false,m.Revision,MatchView(next,m,c.ProfileId));
                if(Terminal(m))throw new ApiFault("match_finished");
                if(action=="cancel")
                {
                    wire.Validate("Empty",payload);
                    if(m.State=="running"&&m.Mode=="automatics")throw new ApiFault("program_frozen");
                    if(m.State=="running"&&m.Mode=="chalk")Settle(next,m,"resigned",1-index);
                    else Settle(next,m,"participant_cancelled",null,"cancelled");
                }
                else if(action=="ready")
                {
                    wire.Validate("Empty",payload);if(m.State is not("waiting" or "ready"))throw new ApiFault("action_invalid");
                    if(m.Mode=="automatics"&&seat.Blueprint is null)throw new ApiFault("program_required");
                    seat.Ready=true;m.Revision++;
                    if(m.Seats.Count==m.Capacity&&m.Seats.All(s=>s.Ready&&s.Connected))StartMatch(next,m);
                }
                else if(action=="chalk.move")
                {
                    wire.Validate("ChalkMove",payload);if(m.Mode!="chalk"||m.State!="running")throw new ApiFault("action_invalid");
                    if(index!=m.CurrentSeat)throw new ApiFault("wrong_turn");
                    Game game=Replay(m);var move=game.Play(new Move(index==m.StarterSeat?Mark.X:Mark.O,(int)Codec.Long(payload,"row"),(int)Codec.Long(payload,"column")));
                    if(!move.Accepted)throw new ApiFault("move_"+move.Rejection.ToString().ToLowerInvariant());
                    m.Clocks[index]=ClockLeft(m,index);m.Anchor=Now;m.Moves.Add(new MoveData{Seat=index,Row=(int)Codec.Long(payload,"row"),Column=(int)Codec.Long(payload,"column")});m.CurrentSeat=1-index;m.Revision++;
                    if(move.Game.Outcome!=GameOutcome.InProgress)Settle(next,m,move.Game.Outcome==GameOutcome.Draw?"board_full":"line",move.Game.Outcome==GameOutcome.Draw?null:index);
                }
                else if(action is "varezhka.signal" or "varezhka.choose")
                {
                    wire.Validate("Direction",payload);if(m.Mode!="varezhka"||m.State!="running")throw new ApiFault("action_invalid");
                    var roles=Roles(m);int direction=Array.IndexOf(new[]{"left","center","right"},Codec.String(payload,"direction"));
                    if(action=="varezhka.signal")
                    {
                        if(index!=roles.Observer)throw new ApiFault("wrong_role");
                        if(direction!=m.PrivateDirections[m.Round*6+m.Step])throw new ApiFault("signal_invalid");
                        MessageRate(seat);seat.ObserverMessages++;m.LastMessage=Codec.String(payload,"direction");m.Revision++;
                    }
                    else
                    {
                        if(index!=roles.Executor)throw new ApiFault("wrong_role");
                        if(direction==m.PrivateDirections[m.Round*6+m.Step])
                        {seat.CorrectExecutorActions++;m.Step++;m.LastMessage=null;m.Revision++;if(m.Step==6){m.CompletedCrossings++;NextRound(next,m,Now);}}
                    }
                }
                else if(action=="support")
                {
                    wire.Validate("Preset",payload);if(m.Mode!="varezhka"||m.State!="running")throw new ApiFault("action_invalid");
                    string preset=Codec.String(payload,"preset");if(preset is not("thanks" or "good_luck" or "well_done"))throw new ApiFault("preset_invalid",400);
                    MessageRate(seat);m.LastMessage=preset;m.Revision++;
                }
                else if(action=="automatics.submit")
                {
                    if(!policy.OwnerApproved)throw new ApiFault("automatics_rules_required");
                    wire.Validate("AutomaticSubmission",payload);
                    if(m.Mode!="automatics"||m.State is not("waiting" or "ready")||seat.Ready)throw new ApiFault("program_frozen");
                    if(Codec.String(payload,"rules_version")!=m.RulesVersion)throw new ApiFault("rules_version_unsupported");
                    var blueprint=System.Text.Json.JsonSerializer.Deserialize<AutomaticsBlueprint>(payload["blueprint"]!.ToJsonString(),Codec.Json)??throw new ApiFault("program_invalid",400);
                    AutomaticsModel.Validate(blueprint);string hash=Codec.CanonicalHash(payload["blueprint"]!);
                    if(hash!=Codec.String(payload,"blueprint_sha256"))throw new ApiFault("blueprint_hash_mismatch",400);
                    seat.Blueprint=blueprint;seat.BlueprintHash=hash;m.Revision++;
                }
                else throw new ApiFault("action_invalid",400);
                return new ApiReply(200,MatchView(next,m,c.ProfileId));
            },(reply,current)=>
            {
                JsonObject snapshot=reply.StatusCode==200?reply.Body:reply.Body["snapshot"] is JsonObject supplied?supplied:MatchView(current,current.Matches[c.MatchId],c.ProfileId);
                var ack=Codec.Obj(new{type=reply.StatusCode==200?"ack":"error",command_id=Codec.Id(b,"command_id"),accepted=reply.StatusCode==200,snapshot});
                if(reply.StatusCode!=200)ack["error"]=reply.Body.DeepClone();
                return new ApiReply(reply.StatusCode,ack);
            });
        });
    }
    private void MessageRate(SeatData seat)
    {seat.MessageTimes.RemoveAll(t=>Now-t>=TimeSpan.FromSeconds(10));if(seat.MessageTimes.Count>=3)throw new ApiFault("message_rate_limited",429,true);seat.MessageTimes.Add(Now);}
    private void StartMatch(World w,MatchData m)
    {
        m.State="running";m.Anchor=Now;m.Revision++;
        foreach(var seat in m.Seats){seat.Binding=BindSource(w,w.Profiles[seat.ProfileId]);seat.BoundHeroes=Squad(w.Profiles[seat.ProfileId]);seat.BoundActiveHero=w.Profiles[seat.ProfileId].ActiveHeroId;seat.ExpeditionLoadout=policy.ExpeditionsEnabled?CaptureExpeditionLoadout(w,w.Profiles[seat.ProfileId]):null;}
        if(policy.OwnerApproved){m.RewardPolicyVersion=ApprovedRules.Rewards;m.ScorePolicyVersion=ApprovedRules.Scores;}
        if(m.Mode=="chalk")
        {
            var previous=w.Matches.Values.Where(old=>old.Id!=m.Id&&old.Mode=="chalk"&&Terminal(old)&&old.Seats.Count==2&&old.Seats.Select(s=>s.ProfileId).Order().SequenceEqual(m.Seats.Select(s=>s.ProfileId).Order())).OrderByDescending(old=>old.Settled).FirstOrDefault();
            m.StarterSeat=previous is null?RandomNumberGenerator.GetInt32(2):m.Seats.FindIndex(s=>s.ProfileId!=previous.Seats[previous.StarterSeat].ProfileId);m.CurrentSeat=m.StarterSeat;
        }
        else if(m.Mode=="automatics")m.Automatics=new AutomaticsState();
        else
        {m.PrivateDirections=Enumerable.Range(0,18).Select(_=>RandomNumberGenerator.GetInt32(3)).ToArray();m.SeedCommitment=Codec.CanonicalHash(Codec.Obj(new{directions=m.PrivateDirections}));}
    }
    private static Game Replay(MatchData m)
    {
        Game game=Game.Create(GameMode.Main);
        foreach(var move in m.Moves)
        {var result=game.Play(new Move(move.Seat==m.StarterSeat?Mark.X:Mark.O,move.Row,move.Column));if(!result.Accepted)throw new ApiFault("match_state_unproven");game=result.Game;}
        return game;
    }
    private long ClockLeft(MatchData m,int seat)=>Math.Max(0,m.Clocks[seat]-(m.State=="running"&&m.CurrentSeat==seat?(long)Math.Max(0,(Now-m.Anchor).TotalMilliseconds):0));
    private static (int Executor,int Observer) Roles(MatchData m)
    {
        var available=Enumerable.Range(0,m.Seats.Count).Where(i=>!m.Seats[i].RoleUnavailable).ToArray();
        if(available.Length<2)return(0,0);
        int desired=(m.Round*6+m.Step)%m.Seats.Count;int executor=available.FirstOrDefault(i=>i>=desired,available[0]);int position=Array.IndexOf(available,executor);
        return(executor,available[(position+1)%available.Length]);
    }
    private void NextRound(World w,MatchData m,DateTimeOffset anchor)
    {
        if(m.Round==2){Settle(w,m,m.CompletedCrossings>=2?"crossings_success":"crossings_incomplete",null);return;}
        m.Round++;m.Step=0;m.Anchor=anchor;m.LastMessage=null;m.Revision++;
    }
    private void Resolve(World w,MatchData m)
    {
        if(Terminal(m))return;
        if(m.Seats.Any(s=>!w.Profiles.ContainsKey(s.ProfileId))){Settle(w,m,"profile_deleted",null,"cancelled");return;}
        if(m.State!="running")
        {if(Now-m.Created>=(m.Mode=="automatics"?TimeSpan.FromSeconds(120):TimeSpan.FromMinutes(10)))Settle(w,m,"waiting_expired",null,"cancelled");return;}
        if(Now<m.Anchor){Settle(w,m,"clock_unproven",null,"interrupted");return;}
        if(m.Mode=="automatics")
        {
            if(m.Automatics is null||m.Seats.Count!=2||m.Seats.Any(s=>s.Blueprint is null)){Settle(w,m,"match_state_unproven",null,"interrupted");return;}
            int due=(int)Math.Min(60,Math.Floor((Now-m.Anchor).TotalMilliseconds/500));
            while(m.Automatics.Tick<due&&!AutomaticsModel.Finished(m.Automatics))
            {m.TickReplay.Add(MeasuredStep(m.Automatics,m.Seats.Select(s=>s.Blueprint!).ToArray()));m.Revision++;}
            if(AutomaticsModel.Finished(m.Automatics))Settle(w,m,m.Automatics.Robots.Any(r=>r.Hp==0)?"knockout":"tick_limit",AutomaticsModel.Winner(m.Automatics));
        }
        else if(m.Mode=="chalk")
        {
            Game game;
            try{game=Replay(m);}catch(ApiFault){Settle(w,m,"match_state_unproven",null,"cancelled");return;}
            if(game.Outcome!=GameOutcome.InProgress){Settle(w,m,game.Outcome==GameOutcome.Draw?"board_full":"line",game.Outcome==GameOutcome.Draw?null:game.Outcome==GameOutcome.XWins?m.StarterSeat:1-m.StarterSeat);return;}
            if(ClockLeft(m,m.CurrentSeat)==0)
            {m.Clocks[m.CurrentSeat]=0;if(m.Seats.All(s=>!s.Connected))Settle(w,m,"both_disconnected",null,"interrupted");else Settle(w,m,"clock_expired",1-m.CurrentSeat);return;}
            var expired=m.Seats.Select((s,i)=>(s,i)).Where(v=>!v.s.Connected&&v.s.Disconnected is DateTimeOffset lost&&Now-lost>=TimeSpan.FromSeconds(15)).ToArray();
            if(expired.Length>0)
            {if(m.Seats.All(s=>!s.Connected))Settle(w,m,"both_disconnected",null,"interrupted");else Settle(w,m,"reconnect_expired",1-expired[0].i);}
        }
        else
        {
            foreach(var seat in m.Seats.Where(s=>!s.Connected&&!s.RoleUnavailable&&s.Disconnected is DateTimeOffset lost&&Now-lost>=TimeSpan.FromSeconds(10)))
            {seat.RoleUnavailable=true;m.Revision++;}
            if(m.Seats.Count(s=>!s.RoleUnavailable)<2){Settle(w,m,"too_few_connected",null,"interrupted");return;}
            while(!Terminal(m)&&Now-m.Anchor>=TimeSpan.FromSeconds(30))NextRound(w,m,m.Anchor.AddSeconds(30));
        }
    }
    private void Settle(World w,MatchData m,string reason,int? winner,string finalState="settled")
    {
        if(Terminal(m))return;
        if(m.Mode=="chalk"&&m.State=="running")m.Clocks[m.CurrentSeat]=ClockLeft(m,m.CurrentSeat);
        m.State=finalState;m.ResultReason=reason;m.WinnerSeat=winner;m.Settled=Now;m.Revision++;
        if(m.RewardPolicyVersion==ApprovedRules.Rewards){ApprovedSettle(w,m,reason,winner,finalState);return;}
        string day=Codec.Day(m.Created),pair=string.Join(':',m.Seats.Select(s=>s.ProfileId.ToString("D")).Order(StringComparer.Ordinal));
        foreach(var seat in m.Seats)
        {
            if(!w.Profiles.TryGetValue(seat.ProfileId,out var p))continue;
            bool eligible=finalState=="settled"&&(m.Mode=="chalk"?winner==m.Seats.IndexOf(seat):seat.Connected&&seat.CorrectExecutorActions>0&&seat.ObserverMessages>0);
            string rewardState=eligible&&(!policy.ArenaConfigured||policy.OwnerApproved)?"pending_policy":"zero";List<string> reasons=[reason];long xp=0;
            if(eligible&&policy.ArenaConfigured&&!policy.OwnerApproved)
            {
                if(Daily(p,"arena:"+day)>=policy.ArenaDailyLimit||Daily(p,"pair:"+day+":"+pair)>=policy.PairDailyLimit)reasons.Add("arena_quota_reached");
                else
                {xp=m.Mode=="chalk"?policy.ChalkWinXp!.Value:m.CompletedCrossings>=2?policy.CoopSuccessXp!.Value:policy.CoopIncompleteXp!.Value;Increment(p,"arena:"+day);Increment(p,"pair:"+day+":"+pair);rewardState=xp>0?"granted":"zero";}
            }
            if(!eligible)reasons.Add("ineligible");
            var receipt=Grant(w,p,Guid.CreateVersion7(),"match:"+m.Id,m.Mode,xp,0,0,0,reasons,seat.BoundHeroes,seat.BoundActiveHero,day,AuthCrypto.HashSecret(m.Id.ToString()),rewardState:rewardState,rulesVersion:m.RulesVersion+(policy.ArenaConfigured?"/"+policy.ArenaPolicyVersion:""));
            m.Receipts[p.Id]=receipt.Id;
        }
    }
    private JsonObject MatchView(World w,MatchData m,Guid profile)
    {
        int self=m.Seats.FindIndex(s=>s.ProfileId==profile);if(self<0)throw new ApiFault("not_found",404);
        var roles=m.Mode=="varezhka"?Roles(m):(Executor:0,Observer:0);
        var view=Codec.Obj(new{type="snapshot",contract_version=Codec.ContractVersion,match_id=m.Id,mode=m.Mode,state=m.State,revision=m.Revision,server_time=Codec.Utc(Now),self_seat=self,
            seats=m.Seats.Select((s,i)=>new{seat=i,alias=s.Alias,connected=s.Connected,ready=s.Ready,role=m.State!="running"?"waiting":m.Mode=="automatics"?"robot":m.Mode=="chalk"?i==m.StarterSeat?"x":"o":i==roles.Executor?"executor":i==roles.Observer?"observer":"support"}).ToArray()});
        if(m.Mode=="automatics")view["automatics"]=Codec.Obj(new{rules_version=m.RulesVersion,tick=m.Automatics?.Tick??0,robots=m.Automatics?.Robots??[],self_blueprint=m.Seats[self].Blueprint,blueprint_hashes=m.Seats.Select(s=>s.BlueprintHash).ToArray()});
        if(m.Mode=="chalk")
        {
            try
            {
                Game game=Replay(m);view["chalk"]=Codec.Obj(new{size=5,line_length=4,board=Enumerable.Range(0,25).Select(i=>game.GetCell(i/5,i%5).ToString().ToLowerInvariant()).ToArray(),current_seat=m.CurrentSeat,
                    clocks_ms=new[]{ClockLeft(m,0),ClockLeft(m,1)},winning_line=game.WinningLine.Select(c=>new{row=c.Row,column=c.Column}).ToArray()});
            }
            catch(ApiFault)when(m.State=="cancelled"&&m.ResultReason=="match_state_unproven"){} // Explicit cancelled result; never fabricate an empty board.
        }
        else if(m.Mode=="varezhka")
        {
            var coop=Codec.Obj(new{round_index=m.Round,step_index=m.Step,round_remaining_ms=m.State=="running"?Math.Max(0,30000-(long)(Now-m.Anchor).TotalMilliseconds):0,completed_crossings=m.CompletedCrossings,executor_seat=roles.Executor,observer_seat=roles.Observer});
            coop["last_message"]=m.LastMessage;view["varezhka"]=coop;
            if(m.State=="running"&&self==roles.Observer&&m.PrivateDirections.Length==18)view["private_clue"]=Codec.Obj(new{direction=new[]{"left","center","right"}[m.PrivateDirections[m.Round*6+m.Step]]});
        }
        if(Terminal(m))
        {
            Guid? receipt=m.Receipts.TryGetValue(profile,out Guid r)?r:null;
            string outcome=m.State is "cancelled" or "interrupted"?m.State:m.Mode is "chalk" or "automatics"?m.WinnerSeat is null?"draw":m.WinnerSeat==self?"win":"loss":m.CompletedCrossings>=2?"success":"incomplete";
            var result=Codec.Obj(new{outcome,reason=m.ResultReason,reward_state=receipt is Guid rid?w.Receipts[rid].RewardState:"ineligible"});
            result["winner_seat"]=m.WinnerSeat;result["receipt_id"]=receipt?.ToString("D");view["result"]=result;
        }
        return view;
    }
}
