#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private string PuzzleDraftJson21() => (puzzle!.Route != null ? new JObject { ["commands"] = new JArray(route) } :
            puzzle.Energy != null ? new JObject { ["edges"] = JArray.FromObject(edges.Select(x => new[] {x.A,x.B}).ToArray()) } :
            new JObject { ["order"] = new JArray(sequence) }).ToString(Formatting.None);
        private void PuzzleHelpUnavailable21(R1Puzzle item)
        {
            page = "puzzles";Begin(item.Title);
            Paragraph("Сохранённую задачу или помощь пока не удалось открыть. Запись оставлена без изменений. Можно выбрать другую задачу.",14);
            ActionButton("PuzzleHelpUnavailableBack21","К задачам",ShowPuzzles);
        }
        private bool RestorePuzzleHelp21()
        {
            localRecordsUnreadable20 = false;
            JObject? records = LocalRecords20("puzzles");PuzzleHelp21 help = PuzzleHelp21.Read(records?[puzzle!.Id]);
            if (localRecordsUnreadable20 || !help.CanSave) { PuzzleHelpUnavailable21(puzzle);return false; }
            hintCount = help.Hints;mistakes = help.Mistakes;RestoreAdaptationFacts22(records?[puzzle!.Id]);return true;
        }
        private void RevealPuzzleHelp21()
        {
            if (contentNotice == null || scroll == null) return;
            UnityEngine.Canvas.ForceUpdateCanvases();
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            var corners = new UnityEngine.Vector3[4];contentNotice.rectTransform.GetWorldCorners(corners);
            float top = -scroll.content.InverseTransformPoint(corners[1]).y;
            scroll.content.anchoredPosition = new UnityEngine.Vector2(0,UnityEngine.Mathf.Clamp(top - 12,0,
                UnityEngine.Mathf.Max(0,scroll.content.rect.height - scroll.viewport.rect.height)));
        }
        private static string PuzzleHelpCopy23(R1Puzzle item, string text, bool walkthrough)
        {
            // Keep other puzzle families on their existing display path; only route help uses the board goal mark.
            string copy = item.Route != null || walkthrough ? DirectionCopy(text) : text;
            return item.Route == null ? copy : System.Text.RegularExpressions.Regex.Replace(copy, "\\bG\\b", "Ц");
        }

        private void PuzzleHelpControls21()
        {
            R1LocalProfile owner = local!;R1Puzzle item = puzzle!;Func<bool> view = CaptureSocialView(false);
            bool Current() => view() && page == "puzzle" && ReferenceEquals(local,owner) && ReferenceEquals(puzzle,item);
            ActionButton("CheckPuzzle","Проверить решение",()=> { if(Current())Run(CheckPuzzle); });
            void OpenHelp(int index, bool unlock)
            {
                if (!Current()) return;
                Run(() =>
                {
                    PuzzleHelp21 saved = owner.SavePuzzleWithHelp21(item.Id,PuzzleDraftJson21(),false,
                        PuzzleHelp21.Progress(unlock ? hintCount + 1 : hintCount,mistakes));
                    PuzzleDraftSaved23();
                    hintCount = saved.Hints;mistakes = saved.Mistakes;
                    feedback = index == 2 ? string.Join("\n",item.Walkthrough.Select(text => PuzzleHelpCopy23(item,text,true))) :
                        PuzzleHelpCopy23(item,item.Hints[index],false);
                    ShowPuzzle();RevealPuzzleHelp21();if(index==2)OpenedWalkthrough22();return Task.CompletedTask;
                });
            }
            if (hintCount < 2)
            {
                int next = hintCount;
                ActionButton("Hint","Подсказка " + (next + 1),()=>OpenHelp(next,true));
            }
            for (int i = 0; i < hintCount; i++)
            {
                int selected = i;
                ActionButton("HintRead21-" + (i + 1),"Перечитать подсказку " + (i + 1),()=>OpenHelp(selected,false));
            }
            if (mistakes >= 3) ActionButton("Walkthrough","Посмотреть разбор",()=>OpenHelp(2,false));
        }
    }
}
