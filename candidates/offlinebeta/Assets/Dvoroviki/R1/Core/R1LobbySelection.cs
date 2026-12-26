#nullable enable
using System;
using Dvoroviki.R1.Wire;
namespace Dvoroviki.R1.Client
{
    public enum LobbyIntent { Create, Join }
    public enum LobbyRoute { Start, RecoverOriginal, CodeRequired, StaleView }
    /// <summary>View selection only. No command identity, queue, authority or storage.</summary>
    public sealed class R1LobbySelection
    {
        public string Mode { get; }
        public int Participants { get; }
        public R1LobbySelection(string mode="chalk",int participants=2)
        {
            if(mode!="chalk"&&mode!="automatics"&&mode!="varezhka" ||
               (mode=="varezhka" ? participants<2||participants>4 : participants!=2))
                throw new ArgumentException("Unknown lobby mode/participant selection.");
            Mode=mode;Participants=participants;
        }
        public R1LobbySelection ForMode(string mode) => new R1LobbySelection(mode,mode=="varezhka"&&Mode=="varezhka"?Participants:2);
        public R1LobbySelection ForParticipants(int count) => new R1LobbySelection(Mode,count);
        public string Caption => (Mode=="chalk"?"Меловая дуэль":Mode=="automatics"?"Автоматика":"Операция Варежка")+" · "+Participants+" участника";
        public LobbyPreparation Prepare(LobbyIntent intent,string? input,bool currentView,bool pending)
        {
            if(!currentView)return new LobbyPreparation(LobbyRoute.StaleView,null);
            if(pending)return new LobbyPreparation(LobbyRoute.RecoverOriginal,null);
            string? code=intent==LobbyIntent.Create?null:(input??"").Trim();
            if(intent!=LobbyIntent.Create&&intent!=LobbyIntent.Join)throw new ArgumentException("Unknown explicit lobby intent.");
            if(intent==LobbyIntent.Join&&string.IsNullOrEmpty(code))return new LobbyPreparation(LobbyRoute.CodeRequired,null);
            return new LobbyPreparation(LobbyRoute.Start,new LobbyEntry(this,intent,code));
        }
    }
    public sealed class LobbyPreparation
    {
        public LobbyRoute Route { get; }
        public LobbyEntry? Entry { get; }
        internal LobbyPreparation(LobbyRoute route,LobbyEntry? entry) { Route=route;Entry=entry; }
    }
    public sealed class LobbyEntry
    {
        public R1LobbySelection Selection { get; }
        public LobbyIntent Intent { get; }
        public string? RoomCode { get; }
        public string RulesVersion => Selection.Mode=="chalk"?WireContractPin.ChalkRules:
                                      Selection.Mode=="automatics"?WireContractPin.AutomaticsRules:WireContractPin.VarezhkaRules;
        public string Caption => (Intent==LobbyIntent.Create?"Найти игру · ":"Войти по коду · ")+Selection.Caption;
        internal LobbyEntry(R1LobbySelection selection,LobbyIntent intent,string? code)
        { Selection=selection;Intent=intent;RoomCode=code; }
    }
}
