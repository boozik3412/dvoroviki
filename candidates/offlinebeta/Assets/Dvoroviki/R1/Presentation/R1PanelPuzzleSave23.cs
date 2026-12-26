#nullable enable
using System;
using System.IO;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private R1LocalProfile? puzzleSaveOwner23;
        private R1Puzzle? puzzleSaveItem23;
        private string puzzleSaveSlot23=string.Empty,puzzleSaveStatus23=string.Empty,puzzleSaveError23=string.Empty;
        private bool puzzleUnsaved23;
        private Text? puzzleSaveNotice23;
        private bool PuzzleSaveOwnerCurrent23()=>ReferenceEquals(local,puzzleSaveOwner23) &&
            ReferenceEquals(puzzle,puzzleSaveItem23) && slot==puzzleSaveSlot23 && local!=null && local.Slot==slot;
        private bool PuzzleDraftUnsaved23()=>puzzleUnsaved23 && PuzzleSaveOwnerCurrent23();
        private void EnsurePuzzleSaveContext23()
        {
            if(PuzzleSaveOwnerCurrent23())return;
            puzzleSaveOwner23=local;puzzleSaveItem23=puzzle;puzzleSaveSlot23=slot;
            puzzleUnsaved23=false;puzzleSaveStatus23=string.Empty;puzzleSaveError23=string.Empty;
        }
        private Func<bool> CapturePuzzleSaveContext23()
        {
            Func<bool> view=CaptureSocialView(false);R1LocalProfile? owner=local;R1Puzzle? item=puzzle;string selectedSlot=slot;
            return ()=>view() && !busy && owner!=null && item!=null && ReferenceEquals(local,owner) &&
                ReferenceEquals(puzzle,item) && slot==selectedSlot && owner.Slot==selectedSlot;
        }
        private static bool PuzzleStorageError23(Exception error)=>error is IOException || error is InvalidDataException || error is UnauthorizedAccessException ||
            error is System.Security.Cryptography.CryptographicException || error is Newtonsoft.Json.JsonException || error is OverflowException;
        private JToken? PuzzleRecordForRecovery23()
        {
            JToken? stored=local!.ReadFeatureRecord("puzzles")?[puzzle!.Id];
            var value=LocalContentResume20.Puzzle(puzzle!,stored);
            if(value.State==LocalResumeState20.Invalid || value.State==LocalResumeState20.Incompatible || !PuzzleHelp21.Read(stored).CanSave)
                throw new InvalidDataException("Saved puzzle record retained.");
            return stored;
        }
        private void PuzzleDraftSaved23()
        {
            EnsurePuzzleSaveContext23();puzzleUnsaved23=false;puzzleSaveError23=string.Empty;puzzleSaveStatus23=string.Empty;
        }
        private void PuzzleSaveFailed23(Exception error,bool reopening)
        {
            // Only bounded diagnostic categories; never expose exception text, paths or payloads.
            puzzleSaveError23=error is InvalidDataException || error is Newtonsoft.Json.JsonException || error is OverflowException
                ? "saved_data_unavailable" : "storage_unavailable";
            puzzleUnsaved23=true;
            puzzleSaveStatus23=reopening
                ? "Сохранённый вариант пока не удалось открыть. Твои правки остались на экране."
                : "Правки видны, но не сохранены. Попробуй сохранить ещё раз. Не закрывай задачу, если хочешь оставить эти правки.";
        }
        private void PuzzleSaveControls23()
        {
            puzzleSaveNotice23=null;
            if(puzzleSaveStatus23.Length>0){puzzleSaveNotice23=Paragraph(puzzleSaveStatus23,14);puzzleSaveNotice23.gameObject.name="PuzzleSaveStatus23";}
            if(!PuzzleDraftUnsaved23())return;
            Func<bool> current=CapturePuzzleSaveContext23();
            ActionButton("PuzzleSaveRetry23","Повторить сохранение",()=>
            {
                if(!current())return;
                SavePuzzleDraft();ShowPuzzle();
            });
            ActionButton("PuzzleReopenSaved23","Открыть сохранённое · эти правки заменятся",()=>
            {
                if(!current())return;
                try { RestorePuzzleDraft();feedback=string.Empty;puzzleSaveStatus23="Открыт сохранённый вариант."; }
                catch(Exception error) when(PuzzleStorageError23(error)) { PuzzleSaveFailed23(error,true); }
                ShowPuzzle();
            });
        }
        private void RevealPuzzleSave23()
        {
            if(!PuzzleDraftUnsaved23() || puzzleSaveNotice23==null || scroll==null)return;
            // Same top-corner reveal as existing help21, so failure and recovery actions are discoverable.
            Canvas.ForceUpdateCanvases();LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            var corners=new Vector3[4];puzzleSaveNotice23.rectTransform.GetWorldCorners(corners);
            float top=-scroll.content.InverseTransformPoint(corners[1]).y;
            scroll.content.anchoredPosition=new Vector2(0,Mathf.Clamp(top-12,0,Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height)));
        }
        private void PuzzleDraftCatalogueNotice23()
        {
            if(!PuzzleDraftUnsaved23())return;
            Paragraph("В задаче «"+puzzle!.Title+"» остались несохранённые правки. Вернись, чтобы сохранить их. Если открыть задачу заново, останется только сохранённый вариант.",14);
            Func<bool> current=CapturePuzzleSaveContext23();
            ActionButton("PuzzleReturnUnsaved23","Вернуться к несохранённым правкам",()=> { if(current())ShowPuzzle(); });
        }
    }
}
