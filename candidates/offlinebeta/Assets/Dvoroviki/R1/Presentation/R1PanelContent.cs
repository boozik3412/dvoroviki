#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private R1Story? story;
        private R1Story.Presentation? presentation;
        private int storyPage;
        private readonly List<string> presented = new List<string>();
        private string? factualAnswer;
        private string personalAnswer = string.Empty; // Never persisted, transmitted or rated.
        private bool evening;
        private R1Puzzle? puzzle;
        private readonly List<string> route = new List<string>(), sequence = new List<string>();
        private readonly List<EnergyPuzzle.Edge> edges = new List<EnergyPuzzle.Edge>();
        private int hintCount, mistakes;
        private Ticket? ticket;
        private void ShowStories()
        {
            personalAnswer = string.Empty; factualAnswer = null;
            LoadReadingPreferences20();localRecordsUnreadable20=false;
            page = "stories"; Begin("Истории · " + Catalogue.Stories.Count);
            ContentConnectionChoice(ShowStories);
            ContentSavedResultsLink();
            Paragraph("Выбери историю и удобную подачу. Закладка сохранит место, а прочитанное можно открыть снова. Материалы беты пока проходят редактуру.", 14);
            JObject? reading = LocalRecords20("reading");
            OfferStoryContinue20(reading);
            ReadingOptions20(ShowStories);
            foreach (R1Story item in Catalogue.Stories)
            {
                R1Story selected = item;
                ReadStoryBookmark(item, reading?[item.Id], out bool completed, out var saved, out int? savedPage);
                string progress = ReadingBookmarkCaption(completed, reading?[item.Id] != null, saved, savedPage);
                if (ContentHasSavedResult("story", item.Id)) progress += "\nЕсть результат, ожидающий проверки.";
                FlowCard(item.Id, item.Title, progress, () => ShowStoryChoices(selected));
            }
        }
        private void ShowStoryChoices(R1Story selected)
        {
            page = "stories";LoadReadingPreferences20();
            if(!LocalStoryCanOpen20(selected))return;
            Begin(selected.Title);
            JObject? reading = LocalRecords20("reading");
            JToken? bookmark = reading?[selected.Id];
            ReadStoryBookmark(selected, bookmark, out bool completed, out var saved, out int? savedPage);
            Paragraph(ReadingBookmarkCaption(completed, bookmark != null, saved, savedPage), 16);
            bool networkChoice = !PreferLocalContent && credentials != null;
            if (networkChoice) Paragraph("Для нового зачёта история начинается с первой страницы. Твоя закладка остаётся доступной при чтении на устройстве.", 14);
            Paragraph("Одна история — одна закладка. Другая подача заменит место чтения, но сохранит отметку о завершении.", 14);
            ContentSavedResultEntry("story", selected.Id);
            OfferContentRestart("story", selected.Id, () => ShowStoryChoices(selected));
            for (int i = 0; i < selected.Presentations.Count; i++)
            {
                int variant = i;
                FlowCard(selected.Id + "-" + i, ReadingPresentationName(selected.Presentations[i]),
                    ReadingChoiceCaption(selected.Presentations[i], completed, saved?.Id, savedPage, networkChoice),
                    () => Run(async () =>
                    {
                        if(!LocalStoryCanOpen20(selected))return;
                        localResumePractice20=false;
                        story = selected; presentation = selected.Presentations[variant]; storyPage = 0; presented.Clear(); factualAnswer = null; personalAnswer = string.Empty; ticket = null;
                        feedbackState.Information("story-question", string.Empty); feedbackState.Information("story-result", string.Empty);
                        Func<bool> openingView = CaptureSocialView();
                        Ticket? openedTicket = await TryContentTicket("story", selected.Id, variant == 0 ? "7_9" : "10_12");
                        if (!openingView()) throw new SocialContextExpiredException();
                        ticket = openedTicket;
                        if (ticket == null) storyPage = local!.ReadingPage(story.Id, presentation.Id, presentation.Pages.Count);
                        ShowStoryPage();
                    }));
            }
            FlowButton("StoryChoicesBack", "Все истории", ShowStories);
        }
        private async Task<Ticket> StartTicket(string kind, string contentId, string? variant = null)
        {
            Func<bool> openingView = CaptureSocialView();
            R1HttpApi selectedApi = api ?? throw new R1ApiException("session_expired",401);
            R1Credentials selectedCredentials = credentials ?? throw new R1ApiException("session_expired",401);
            var cancel = lifetime.Token;
            try { await RefreshProfile(); }
            catch when (!openingView()) { throw new SocialContextExpiredException(); }
            if (!openingView()) throw new SocialContextExpiredException();
            Ticket opened;
            try { opened = await selectedApi.PostAsync<TicketRequest, Ticket>("/v1/tickets", new TicketRequest { command_id = Guid.NewGuid().ToString("D"), expected_revision = profile!.revision,
                kind = kind, content_id = contentId, content_version = "r1-v001", presentation = variant }, selectedCredentials, cancel); }
            catch when (!openingView()) { throw new SocialContextExpiredException(); }
            if (!openingView()) throw new SocialContextExpiredException();
            return opened;
        }
        private void ShowStoryPage() => RenderStoryPage37(true);
        private void RenderStoryPage37(bool saveBookmark)
        {
            page = "story-page"; Begin(story!.Title);
            R1Story.Page current = presentation!.Pages[storyPage];
            if (storyPage == presented.Count) presented.Add(current.Id);
            if (saveBookmark) local!.SaveReading(story.Id, story.Family, presentation.Id, storyPage, false);
            Paragraph(ReadingModeCaption() + " · страница " + (storyPage + 1) + " / " + presentation.Pages.Count, 14);
            ReadingStoryBody20(current.Text, UnityEngine.Mathf.RoundToInt(20 * readingTextPercent20 / 100f));
            ReadingOptions20(ShowStoryPage);
            if (storyPage > 0) FlowButton("StoryPrevious", "Предыдущая страница", () => { storyPage--; ShowStoryPage(); });
            FlowButton("StoryNext", storyPage + 1 < presentation.Pages.Count ? "Дальше" : "К вопросам", () =>
            { if (storyPage + 1 < presentation.Pages.Count) { storyPage++; ShowStoryPage(); } else ShowStoryQuestion(); });
            FlowButton("ReadingCatalogue", "К историям · место сохранено", ShowStories);
        }
        private void ShowStoryQuestion()
        {
            page = "story-question"; Begin("О чём была история?");
            Paragraph(ReadingModeCaption() + " · вопросы к истории", 14);
            Paragraph(presentation!.FactualPrompt, UnityEngine.Mathf.RoundToInt(20 * readingTextPercent20 / 100f));
            foreach (R1Story.Option option in presentation.FactualOptions)
            {
                R1Story.Option selected = option;
                FlowCard("Answer" + option.Id, option.Text, string.Empty, () =>
                {
                    factualAnswer = selected.Correct ? selected.Id : null;
                    feedback = (selected.Correct ? "Верно. " : "Давай вспомним. ") + selected.Explanation;
                    ShowStoryQuestion();
                });
            }
            FeedbackParagraph();
            if (factualAnswer != null) ActionButton("StoryPersonal", "Продолжить", ShowReflection);
            ActionButton("Reread", "Перечитать эту подачу с начала", () => { storyPage = 0; ShowStoryPage(); });
            ActionButton("QuestionCatalogue", "К историям · место сохранено", ShowStories);
        }
        private void ShowReflection()
        {
            page = "reflection"; Begin("А что думаешь ты?"); Paragraph(presentation!.PersonalPrompt);
            Paragraph("Можно обсудить вслух или пропустить. Ответ не записывается, не отправляется и не оценивается.", 14);
            ActionButton("FinishStory", "Обсудили / закончить", () => Run(FinishStory));
            ActionButton("SkipReflection", "Пропустить личный ответ", () => Run(FinishStory));
            ActionButton("ReflectionCatalogue", "К историям без завершения", ShowStories);
        }
        private async Task FinishStory()
        {
            Func<bool> completionView = CaptureSocialView();
            local!.SaveReading(story!.Id, story.Family, presentation!.Id, storyPage, true);
            personalAnswer = string.Empty;
            if (!localResumePractice20 && credentials != null && (ticket != null || HasPendingContent("story", story.Id)))
            {
                try { await SubmitCompletion("story", new StoryAnswer { answer_id = factualAnswer!, presented_page_ids = presented.ToArray() }); }
                catch when (!completionView()) { throw new SocialContextExpiredException(); }
            }
            else feedback = "История отмечена как прочитанная на этом устройстве. Награда за это чтение не начислена.";
            if (!completionView()) throw new SocialContextExpiredException();
            // Feedback is page-scoped: carry this completion's message to its result page.
            string completionFeedback = feedback;
            page = "story-result"; feedback = completionFeedback;
            ShowStoryResult();
        }
        private string? puzzleTypeFilter, puzzleDifficultyFilter;
        private void ShowPuzzles()
        {
            personalAnswer=string.Empty;localRecordsUnreadable20=false;EnsureAdaptationContext22();
            page = "puzzles"; Begin("Задачи Глифа и Люмы");
            PuzzleDraftCatalogueNotice23();
            JObject? savedPuzzles20=LocalRecords20("puzzles");
            if (puzzleTypeFilter == null) OfferPuzzleContinue20(savedPuzzles20);
            ContentConnectionChoice(ShowPuzzles);
            ContentSavedResultsLink();
            Paragraph("Выбирай по интересу. Подсказки не уменьшают награду; решённые задачи доступны для практики.", 14);
            PuzzleAdaptationOffers22(puzzleTypeFilter);
            // Manual selections may save adaptation state; bind them before any callback I/O.
            Func<bool> materialView22=CaptureSocialView(false);
            R1LocalProfile? materialOwner22=local;
            string materialSlot22=slot;
            string? materialType22=puzzleTypeFilter;
            bool MaterialSelectionCurrent22()=>materialView22() && ReferenceEquals(materialOwner22,local) &&
                materialSlot22==slot && materialType22==puzzleTypeFilter;
            if (puzzleTypeFilter == null)
            {
                Paragraph("Все задачи · выбери тип", 18).name = "PuzzleCatalogHeading35";
                foreach (string type in new[] { "route", "energy_network", "lyuma_sequence" })
                {
                    string selectedType = type;
                    R1Puzzle[] group = Catalogue.Puzzles.Where(x => x.Type == type).ToArray();
                    if (group.Length == 0) continue;
                    FlowCard("PuzzleType-" + type, PuzzleTypeName(type), PuzzleGroupProgress(group),
                        () => { if(!MaterialSelectionCurrent22())return;SelectPuzzleType22(selectedType); });
                }
                return;
            }
            R1Puzzle[] typed = Catalogue.Puzzles.Where(x => x.Type == puzzleTypeFilter).ToArray();
            Paragraph(PuzzleTypeName(puzzleTypeFilter) + " · " + PuzzleGroupProgress(typed), 16);
            FlowButton("PuzzleTypes", "Другой тип задачи", () => { puzzleTypeFilter = null; puzzleDifficultyFilter = null; ShowPuzzles(); });
            if (puzzleDifficultyFilter == null)
            {
                Paragraph(PuzzleTypeName(puzzleTypeFilter) + " · выбери сложность", 18).name = "PuzzleCatalogHeading35";
                foreach (string level in new[] { "intro", "practice", "challenge" })
                {
                    string selectedLevel = level;
                    R1Puzzle[] group = typed.Where(x => x.Difficulty == level).ToArray();
                    if (group.Length == 0) continue;
                    FlowCard("PuzzleDifficulty-" + level, PuzzleDifficultyName(level), PuzzleGroupProgress(group),
                        () => { if(!MaterialSelectionCurrent22())return;SelectPuzzleLevel22(selectedLevel); });
                }
                return;
            }
            R1Puzzle[] available = typed.Where(x => x.Difficulty == puzzleDifficultyFilter).ToArray();
            Paragraph(PuzzleTypeName(puzzleTypeFilter) + " · " + PuzzleDifficultyName(puzzleDifficultyFilter) + " · задач: " + available.Length, 18).name = "PuzzleCatalogHeading35";
            FlowButton("PuzzleDifficulties", "Выбрать сложность", () => { puzzleDifficultyFilter = null; ShowPuzzles(); });
            foreach (R1Puzzle item in available)
            {
                R1Puzzle selected = item;
                string progress = PuzzleProgress20(item,savedPuzzles20);
                if (ContentHasSavedResult("puzzle", item.Id)) progress += "\nРезультат ожидает проверки.";
                FlowCard(item.Id, item.Title, progress, () => Run(async () =>
                {
                    if(!LocalPuzzleCanOpen20(selected))return;
                    localResumePractice20=false;
                    puzzle = selected; route.Clear(); edges.Clear(); sequence.Clear(); hintCount = mistakes = 0; ticket = null; feedback = "";
                    feedbackState.Information("puzzle", string.Empty);
                    Func<bool> openingView = CaptureSocialView();
                    Ticket? openedTicket = await TryContentTicket("puzzle", selected.Id);
                    if (!openingView()) throw new SocialContextExpiredException();
                    ticket = openedTicket;
                    RestorePuzzleDraft();if(!RestorePuzzleHelp21())return;
                    ShowPuzzle(); scroll!.verticalNormalizedPosition = 1;
                }));
                ContentSavedResultEntry("puzzle", item.Id);
                OfferContentRestart("puzzle", item.Id, ShowPuzzles);
            }
        }
        private void ShowPuzzle()
        {
            page = "puzzle"; Begin(puzzle!.Title, false);EnsurePuzzleSaveContext23();
            Func<bool> draftView23=CapturePuzzleSaveContext23();PuzzleSaveControls23();
            Paragraph(puzzle.Prompt.Replace("S", "старта").Replace("G", "цели"));
            if (puzzle.Route != null)
            {
                RoutePuzzle map = puzzle.Route;
                RouteDraftPreview preview = map.Preview(route);
                Paragraph("Черновик маршрута · СТ — старт, Ц — цель; ● — ты здесь, · — путь, ! — ошибка.", 14);
                for (int y = 0; y < map.Size; y++) RouteDraftRow(map, preview, y);
                Paragraph(PuzzleDraftUnsaved23()?preview.StatusText.Replace("Команды сохранены.","Команды пока только на экране."):preview.StatusText, 16);
                Paragraph("Команды: " + (route.Count == 0 ? "пока нет" :
                    string.Join(" · ", route.Select((direction, index) =>
                        (index + 1) + ". " + DirectionWord(direction) + (preview.FailureStep == index + 1 ? " (!)" : "")))), 16);
                foreach (string direction in new[] { "U", "R", "D", "L" })
                { string choice = direction; ActionButton("Route" + direction, DirectionWord(direction), () => { if(!draftView23() || route.Count>=12)return;route.Add(choice); SavePuzzleDraft(); ShowPuzzle(); }); }
                ActionButton("UndoRoute", "Убрать последний шаг", () => { if(!draftView23() || route.Count==0)return;route.RemoveAt(route.Count - 1); SavePuzzleDraft(); ShowPuzzle(); });
            }
            else if (puzzle.Energy != null)
            {
                EnergyPuzzle map = puzzle.Energy;
                EnergyDraftPreview preview = EnergyDraftPreview.Create(map, edges);
                Paragraph("Черновик сети · связи: " + edges.Count + "/" + map.MaximumEdges +
                    ". Целей соединено с источником: " + preview.ConnectedTargets + "/" + map.Targets.Count + ".", 16);
                Paragraph("И — источник, Ц — цель; ● — соединён с источником, ○ — пока нет. Сплошная линия — выбрана, пунктир — доступна.", 14);
                EnergyDraftField(map, preview);
                if (preview.AtLimit) Paragraph("Лимит связей достигнут. Сначала убери одну выбранную связь, чтобы добавить другую.", 16);
                foreach (EnergyPuzzle.Edge edge in map.Edges)
                {
                    EnergyPuzzle.Edge chosen = edge; bool selected = preview.IsSelected(edge);
                    string action = selected ? "Убрать связь " : preview.AtLimit ? "Лимит — связь " : "Добавить связь ";
                    ActionButton("Edge" + edge.A + edge.B, action + edge.A + " — " + edge.B, () =>
                    {
                        if(!draftView23())return;
                        if (PuzzleDraftEditing.ToggleEdge(map, edges, chosen)) SavePuzzleDraft();
                        else feedback = "Лимит связей: " + map.MaximumEdges + ". Убери выбранную связь и попробуй снова.";
                        ShowPuzzle();
                    });
                }
            }
            else if (puzzle.Sequence != null)
            {
                SequencePuzzle map = puzzle.Sequence;
                SequenceDraftPreview preview = SequenceDraftPreview.Create(map, sequence);
                foreach (string clue in map.Clues) Paragraph(clue, 16);
                Paragraph("Черновик порядка · выбрано " + sequence.Count + "/" + map.Cards.Count +
                    ", осталось: " + preview.Remaining + ". Нажми выбранную карточку, чтобы убрать её.", 16);
                if (sequence.Count == 0) Paragraph("Порядок пока пуст. Добавь первую карточку.", 16);
                foreach (string id in preview.Order)
                {
                    SequencePuzzle.Card card = map.Cards.Single(x => x.Id == id);
                    string selectedId = card.Id;
                    ActionButton("Sequence" + selectedId, preview.Position(selectedId) + ". Убрать: " + card.Label, () =>
                    { if(!draftView23())return;PuzzleDraftEditing.ToggleCard(map, sequence, selectedId); SavePuzzleDraft(); ShowPuzzle(); });
                }
                foreach (SequencePuzzle.Card card in map.Cards.Where(x => preview.Position(x.Id) == 0))
                {
                    string selectedId = card.Id;
                    ActionButton("Sequence" + selectedId, "Добавить: " + card.Label, () =>
                    { if(!draftView23())return;PuzzleDraftEditing.ToggleCard(map, sequence, selectedId); SavePuzzleDraft(); ShowPuzzle(); });
                }
                ActionButton("UndoSequence", "Убрать последнюю карточку", () => { if(!draftView23() || sequence.Count==0)return;sequence.RemoveAt(sequence.Count - 1); SavePuzzleDraft(); ShowPuzzle(); });
            }
            OfferContentRestart("puzzle",puzzle.Id,ShowPuzzles);
            PuzzleHelpControls21();
            FeedbackParagraph();
            ActionButton("PuzzleCatalogue", PuzzleDraftUnsaved23()?"К задачам · есть несохранённые правки":"К задачам", () => {if(draftView23())ShowPuzzles();});
            RevealPuzzleSave23();
        }
        private void EnergyDraftField(EnergyPuzzle map, EnergyDraftPreview preview)
        {
            RectTransform field = Rect("EnergyDraftField", content!);
            field.gameObject.AddComponent<LayoutElement>().preferredHeight = 260 * scale;
            RectTransform drawing = Rect("EnergyConnections", field); Stretch(drawing, 36 * scale);
            drawing.gameObject.AddComponent<EnergyDraftGraphic>().Bind(map, preview, scale);
            foreach (EnergyPuzzle.Node node in map.Nodes)
            {
                Image tile = Image("EnergyNode" + node.Id, drawing, new Color32(25, 66, 112, 255));
                tile.raycastTarget = false;
                RectTransform rect = tile.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(preview.Horizontal(node.Id), 1 - preview.Vertical(node.Id));
                rect.anchoredPosition = Vector2.zero; rect.sizeDelta = new Vector2(56 * scale, 52 * scale);
                string role = node.Id == map.Source ? " И" : map.Targets.Contains(node.Id) ? " Ц" : "";
                Text label = Label("EnergyNodeLabel" + node.Id, rect, node.Id + role + "\n" +
                    (preview.IsConnected(node.Id) ? "●" : "○"), Mathf.RoundToInt(14 * scale));
                label.alignment = TextAnchor.MiddleCenter; Stretch(label.rectTransform, 2);
            }
        }
        private void RouteDraftRow(RoutePuzzle map, RouteDraftPreview preview, int y)
        {
            // Equal-width cells keep the existing grid readable with proportional fonts.
            RectTransform row = Rect("RouteDraftRow" + y, content!);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 52 * scale;
            for (int x = 0; x < map.Size; x++)
            {
                Text cell = Label("RouteDraftCell" + x + "-" + y, row,
                    preview.CellCaption(new GridPoint(x, y)), Mathf.RoundToInt(16 * scale));
                cell.alignment = TextAnchor.MiddleCenter; cell.raycastTarget = false;
                cell.color = ContentInk25;
                var size = cell.gameObject.AddComponent<LayoutElement>();
                size.minWidth = 0; size.preferredWidth = 1; size.flexibleWidth = 1;
                size.minHeight = size.preferredHeight = 52 * scale;
            }
        }
        private static string DirectionWord(string direction) => direction switch { "U" => "↑ Вверх", "R" => "→ Вправо", "D" => "↓ Вниз", "L" => "← Влево", _ => direction };
        private void SavePuzzleDraft()
        {
            feedback = string.Empty; // An edited answer cannot retain a previous verdict.
            EnsurePuzzleSaveContext23();
            try
            {
                PuzzleRecordForRecovery23(); // Preserve malformed/future saved records before any write.
                local!.SavePuzzle(puzzle!.Id, PuzzleDraftJson21(), false);
                PuzzleDraftSaved23();puzzleSaveStatus23="Черновик сохранён на этом устройстве.";
            }
            catch(Exception error) when(PuzzleStorageError23(error)) { PuzzleSaveFailed23(error,false); }
        }
        private void RestorePuzzleDraft()
        {
            // Parse completely before replacing a visible unsaved draft. Reopen performs no write.
            JToken? stored=PuzzleRecordForRecovery23();
            string? saved=stored?["answer"]?.ToString(Formatting.None);
            var restoredRoute=new List<string>();var restoredEdges=new List<EnergyPuzzle.Edge>();var restoredSequence=new List<string>();
            if(saved!=null)
            {
                JObject value=JObject.Parse(saved);
                if(puzzle!.Route!=null)restoredRoute.AddRange(StrictContentJson.Strings(value["commands"],0,12));
                else if(puzzle.Energy!=null)
                {
                    foreach(JToken pair in StrictContentJson.Array(value["edges"],0,puzzle.Energy.MaximumEdges))
                    {
                        string[] ids=StrictContentJson.Strings(pair,2,2);
                        restoredEdges.Add(puzzle.Energy.Edges.Single(x=>x.A==ids[0]&&x.B==ids[1]||x.A==ids[1]&&x.B==ids[0]));
                    }
                }
                else restoredSequence.AddRange(StrictContentJson.Strings(value["order"],0,puzzle.Sequence!.Cards.Count));
            }
            PuzzleHelp21 help=PuzzleHelp21.Read(stored);
            route.Clear();route.AddRange(restoredRoute);edges.Clear();edges.AddRange(restoredEdges);sequence.Clear();sequence.AddRange(restoredSequence);
            hintCount=help.Hints;mistakes=help.Mistakes;RestoreAdaptationFacts22(stored);PuzzleDraftSaved23();
        }
        private static string DirectionCopy(string text) => System.Text.RegularExpressions.Regex.Replace(text, "\\b[URDL]\\b", match => DirectionWord(match.Value));
        private async Task CheckPuzzle()
        {
            Func<bool> completionView = CaptureSocialView();
            JObject answer; ICompletionAnswer wire;
            if (puzzle!.Route != null)
            { answer = new JObject { ["commands"] = new JArray(route) }; wire = new RouteCommandsAnswer { commands = route.ToArray() }; }
            else if (puzzle.Energy != null)
            { string[][] pairs = edges.Select(x => new[] { x.A, x.B }).ToArray(); answer = new JObject { ["edges"] = JArray.FromObject(pairs) }; wire = new EnergyPairsAnswer { edges = pairs }; }
            else { answer = new JObject { ["order"] = new JArray(sequence) }; wire = new SequenceAnswer { order = sequence.ToArray() }; }
            string json = answer.ToString(Formatting.None); PuzzleAnswer result = puzzle.Evaluate(json);
            PuzzleHelp21 help = local!.SavePuzzleWithAdaptation22(puzzle,json,result.Kind == AnswerKind.Solved,
                PuzzleHelp21.Progress(hintCount,result.Kind == AnswerKind.Solved ? mistakes : mistakes + 1),puzzleWalkthroughViewed22);
            PuzzleDraftSaved23();
            hintCount = help.Hints;mistakes = help.Mistakes;feedback = result.Message;
            if (result.Kind == AnswerKind.Solved)
            {
                if (!localResumePractice20 && credentials != null && (ticket != null || HasPendingContent("puzzle", puzzle.Id)))
                {
                    try { await SubmitCompletion("puzzle", wire); }
                    catch when (!completionView()) { throw new SocialContextExpiredException(); }
                }
                else feedback += " Решение сохранено на этом устройстве. Награда за это решение не начислена.";
                if (!completionView()) throw new SocialContextExpiredException();
                ShowPuzzleResult();
            }
            else ShowPuzzle();
        }
        private Task SubmitCompletion(string kind, ICompletionAnswer answer) =>
            SubmitContentOnce(kind, kind == "story" ? story!.Id : puzzle!.Id, answer);
        // Local guest flow is implemented in R1PanelNearby; reading/puzzles above remain unchanged.
    }
}
