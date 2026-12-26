#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Newtonsoft.Json.Linq;
namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private R1LocalProfile? adaptationOwner22;
        private string adaptationNotice22=string.Empty;
        private bool adaptationWriteNotice22;
        private bool puzzleWalkthroughViewed22;
        private static bool AdaptationDataError22(Exception e)=>e is IOException || e is InvalidDataException ||
            e is Newtonsoft.Json.JsonException || e is System.Security.Cryptography.CryptographicException;
        private void EnsureAdaptationContext22()
        {
            if(ReferenceEquals(adaptationOwner22,local))return;
            adaptationOwner22=local;adaptationNotice22=string.Empty;adaptationWriteNotice22=false;
            puzzleTypeFilter=null;puzzleDifficultyFilter=null;puzzleWalkthroughViewed22=false;
        }
        private PuzzleAdaptation22Store AdaptationStore22()=>new PuzzleAdaptation22Store(local!,Catalogue.Puzzles);
        private void AdaptationUnavailable22(bool write)
        {
            adaptationWriteNotice22=write;
            adaptationNotice22=write?"Не удалось сохранить подбор сложности. Решение не отменено; уровень можно выбрать вручную.":
                "Сохранённый подбор сложности пока недоступен. Запись не изменена; уровень можно выбрать вручную.";
        }
        private PuzzleAdaptation22Snapshot? SyncAdaptation22()
        {
            EnsureAdaptationContext22();
            try
            {
                PuzzleAdaptation22Snapshot state=AdaptationStore22().Synchronize();
                if(!adaptationWriteNotice22 || state.SavedChanges){adaptationNotice22=string.Empty;adaptationWriteNotice22=false;}
                return state;
            }
            catch(Exception e) when(AdaptationDataError22(e)){AdaptationUnavailable22(e is IOException && !(e is InvalidDataException));return null;}
        }
        private void RestoreAdaptationFacts22(JToken? saved)
        {
            EnsureAdaptationContext22();puzzleWalkthroughViewed22=false;
            try { if(saved is JObject record)puzzleWalkthroughViewed22=PuzzleAdaptation22Facts.ReadViewed(record); }
            catch(Exception e) when(AdaptationDataError22(e)){AdaptationUnavailable22(false);}
        }
        private void OpenedWalkthrough22()
        {
            // Called only after the actual help text and its viewport have been shown.
            puzzleWalkthroughViewed22=true;
            try { local!.MarkPuzzleWalkthrough22(puzzle!.Id); }
            catch(Exception e) when(AdaptationDataError22(e)){AdaptationUnavailable22(true);}
        }
        private void SelectPuzzleType22(string type)
        {
            EnsureAdaptationContext22();PuzzleAdaptation22Snapshot? state=SyncAdaptation22();
            puzzleTypeFilter=type;puzzleDifficultyFilter=state?.For(type).Selected;ShowPuzzles();
        }
        private void SelectPuzzleLevel22(string level)
        {
            if(puzzleTypeFilter==null)return;
            string type=puzzleTypeFilter;
            try { AdaptationStore22().Choose(type,level);adaptationNotice22=string.Empty;adaptationWriteNotice22=false; }
            catch(Exception e) when(AdaptationDataError22(e)){AdaptationUnavailable22(true);}
            puzzleDifficultyFilter=level;ShowPuzzles(); // Manual material choice remains possible when auxiliary saving fails.
        }
        private void PuzzleAdaptationOffers22(string? selectedType)
        {
            PuzzleAdaptation22Snapshot? state=SyncAdaptation22();
            if(adaptationNotice22.Length>0)Paragraph(adaptationNotice22,14);
            if(state==null)return;
            foreach(string type in new[]{"route","energy_network","lyuma_sequence"})
            {
                if(selectedType!=null && selectedType!=type)continue;
                PuzzleAdaptation22Offer? offer=state.For(type).Offer;if(offer==null)continue;
                Paragraph(PuzzleTypeName(type)+" · подбор можно изменить",18);
                Paragraph(offer.Direction=="harder"?
                    "Три новые задачи решены без второй подсказки. Можно попробовать следующий уровень.":
                    "В двух задачах был открыт полный разбор. Можно попробовать более простой уровень.",14);
                Func<bool> view=CaptureSocialView(false);R1LocalProfile owner=local!;
                void Decide(bool accept)
                {
                    if(!view() || !ReferenceEquals(owner,local))return;
                    try
                    {
                        var updated=AdaptationStore22().Decide(type,offer.Event,accept);
                        adaptationNotice22=string.Empty;adaptationWriteNotice22=false;
                        puzzleTypeFilter=type;puzzleDifficultyFilter=updated.For(type).Selected;ShowPuzzles();
                    }
                    catch(Exception e) when(AdaptationDataError22(e)){AdaptationUnavailable22(true);ShowPuzzles();}
                }
                FlowButton("AdaptationAccept22-"+type,"Попробовать «"+PuzzleDifficultyName(offer.To)+"»",()=>Decide(true));
                FlowButton("AdaptationDecline22-"+type,"Оставить выбранную сложность",()=>Decide(false));
            }
        }
    }
}
