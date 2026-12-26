#nullable enable
using System;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        // Resume is an explicit local practice route, never a replay of a pending server command.
        private bool localResumePractice20;
        private int readingTextPercent20=100;
        private bool readingPreferencesWritable20=true;
        private bool localRecordsUnreadable20;
        private JObject? LocalRecords20(string name)
        {
            try { return local!.ReadFeatureRecord(name); }
            catch(Exception error) when(error is IOException || error is InvalidDataException || error is System.Security.Cryptography.CryptographicException || error is Newtonsoft.Json.JsonException)
            { localRecordsUnreadable20=true;return null; }
        }
        private void LoadReadingPreferences20()
        {
            try
            {
                ReadingPreferences20 value=local!.LoadReadingPreferences20();
                readingTextPercent20=value.TextPercent;evening=value.Evening;readingPreferencesWritable20=value.CanSave;
            }
            catch(Exception error) when(error is IOException || error is System.Security.Cryptography.CryptographicException || error is Newtonsoft.Json.JsonException)
            { readingTextPercent20=100;evening=false;readingPreferencesWritable20=false; }
        }
        private UnityEngine.UI.Text ReadingStoryBody20(string value, int size)
        {
            // Text implements ILayoutElement: its preferredHeight uses its actual laid-out width
            // and pixelsPerUnit. Do not cache heading-based Measure in a LayoutElement here.
            // Existing RefreshContentMeasurements skips this native Text-only reading body.
            return Label("ReadingStoryBody20", content!, value, UnityEngine.Mathf.RoundToInt(size * scale));
        }
        private void ReadingOptions20(Action refresh)
        {
            bool readingPage=page=="story-page";
            var status=Paragraph(readingPage?(18*readingTextPercent20/100f).ToString("0.#"):"Текст истории: " + readingTextPercent20 + "%",14);
            status.name="ReadingSizeStatus29";
            if(!readingPreferencesWritable20)
            { Paragraph("Настройки чтения пока не удалось восстановить. Сохранённая запись не изменена.",14);return; }
            long view=socialViewGeneration;string selectedView=page;var owner=local;var selectedStory=story;var selectedPresentation=presentation;int selectedPage=storyPage;
            bool Current() => this!=null && isActiveAndEnabled && IsOpen && page==selectedView && view==socialViewGeneration &&
                ReferenceEquals(local,owner) && ReferenceEquals(story,selectedStory) && ReferenceEquals(presentation,selectedPresentation) && storyPage==selectedPage;
            void Change(int percent,bool nextEvening)
            {
                if(!Current() || !readingPreferencesWritable20)return;
                float position=scroll!.verticalNormalizedPosition;
                Run(()=>
                {
                    if(!Current())return System.Threading.Tasks.Task.CompletedTask;
                    owner!.SaveReadingPreferences20(percent,nextEvening);LoadReadingPreferences20();
                    status.text=readingPage?(18*readingTextPercent20/100f).ToString("0.#"):"Текст истории: "+readingTextPercent20+"%";
                    // Resize the same complete Text: no ShowStoryPage, bookmark write, page change or network action.
                    if(readingBody25!=null)readingBody25.fontSize=UnityEngine.Mathf.RoundToInt(18*readingTextPercent20/100f*scale);
                    foreach(var sizeButton in content!.GetComponentsInChildren<UnityEngine.UI.Button>(false))
                        if(sizeButton.name.StartsWith("ReadingSize",StringComparison.Ordinal) &&
                            int.TryParse(sizeButton.name.Substring("ReadingSize".Length),out int choice))
                            sizeButton.transform.Find("Label").GetComponent<UnityEngine.UI.Text>().text=
                                "Текст "+choice+"%"+(choice==readingTextPercent20?" · выбран":"");
                    content.Find("Evening").Find("Label").GetComponent<UnityEngine.UI.Text>().text=
                        evening?"Вечернее чтение · выключить":"Включить вечернее чтение";
                    readingScrollRestore29=position;QueueReference24Presentation();
                    return System.Threading.Tasks.Task.CompletedTask;
                });
            }
            if(readingPage)
            {
                var row=Rect("ReadingSizeControls29",content!);
                var layout=row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();layout.spacing=8;
                layout.childControlWidth=layout.childControlHeight=true;layout.childForceExpandWidth=false;layout.childForceExpandHeight=false;
                layout.childAlignment=UnityEngine.TextAnchor.MiddleCenter;
                row.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight=scale>1.25f?68:52;
                foreach(int direction in new[]{-1,1})
                {
                    int step=direction;
                    var button=FlowButton(step<0?"ReadingDecrease29":"ReadingIncrease29",step<0?"А-":"А+",()=>
                    {
                        if(!Current())return;
                        int[] sizes={78,89,100,111,125,150};int choice=readingTextPercent20;
                        foreach(int candidate in sizes)
                            if(step<0 && candidate<readingTextPercent20 || step>0 && candidate>readingTextPercent20)
                            { choice=candidate;if(step>0)break; }
                        if(choice!=readingTextPercent20)Change(choice,evening);
                    });
                    button.transform.SetParent(row,false);var size=button.GetComponent<UnityEngine.UI.LayoutElement>();
                    size.minWidth=size.preferredWidth=scale>1.25f?52:44;size.flexibleWidth=0;
                    if(step<0)readingDecrease29=button;else readingIncrease29=button;
                }
                status.transform.SetParent(row,false);status.transform.SetSiblingIndex(1);
                if(ticket==null)
                {
                    var offlineChip=Image("ReadingOfflineChip31",row,new UnityEngine.Color32(232,240,216,255));offlineChip.raycastTarget=false;offlineChip.transform.SetAsFirstSibling();
                    var offline=Label("ReadingOffline31",offlineChip.transform,"Без сети",UnityEngine.Mathf.RoundToInt(11*scale));Stretch(offline.rectTransform,4);
                    offline.font=BookFont28("Rubik-500");offline.color=BookTeal28;offline.alignment=UnityEngine.TextAnchor.MiddleCenter;
                    var chip=offlineChip.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();chip.minWidth=chip.preferredWidth=55*scale;chip.flexibleWidth=0;chip.preferredHeight=24*scale;
                }
                status.font=BookFont28("Rubik-500");status.color=ContentInk25;status.alignment=UnityEngine.TextAnchor.MiddleCenter;
                var statusSize=status.GetComponent<UnityEngine.UI.LayoutElement>();statusSize.minWidth=0;statusSize.preferredWidth=1;statusSize.flexibleWidth=1;
            }
            if(!readingPage)foreach(int percent in new[]{100,125,150})
            {
                int choice=percent;
                FlowButton("ReadingSize"+percent,"Текст "+percent+"%"+(percent==readingTextPercent20?" · выбран":""),()=>Change(choice,evening));
            }
            FlowButton("Evening",evening?"Вечернее чтение · выключить":"Включить вечернее чтение",()=>Change(readingTextPercent20,!evening));
        }
        private void OfferStoryContinue20(JObject? records)
        {
            if(localRecordsUnreadable20) { Paragraph("Закладки пока недоступны. Сохранения не изменены.",14);return; }
            var latest=Catalogue.Stories.Select(item=>new { Item=item,Resume=LocalContentResume20.Story(item,records?[item.Id]),Order=LocalContentResume20.Order(records?[item.Id]) })
                .Where(x=>x.Resume.State==LocalResumeState20.Ready).OrderByDescending(x=>x.Order).ThenBy(x=>x.Item.Id,StringComparer.Ordinal).FirstOrDefault();
            if(latest==null)return;
            FlowCard("ContinueStory20","Продолжить: "+latest.Item.Title,
                ReadingPresentationName(latest.Item.Presentations.Single(x=>x.Id==latest.Resume.Presentation))+" · страница "+(latest.Resume.Page+1)+" · без сетевой награды",
                ()=>ContinueStory20(latest.Item));
        }
        private void ContinueStory20(R1Story selected)
        {
            // Read current record again at click; no captured stale bookmark or another profile's data.
            localRecordsUnreadable20=false;var records=LocalRecords20("reading");var resume=LocalContentResume20.Story(selected,records?[selected.Id]);
            if(localRecordsUnreadable20 || resume.State!=LocalResumeState20.Ready) { ShowStories();return; }
            localResumePractice20=true;story=selected;presentation=selected.Presentations.Single(x=>x.Id==resume.Presentation);
            storyPage=resume.Page;ticket=null;presented.Clear();factualAnswer=null;personalAnswer=string.Empty;
            feedbackState.Information("story-question",string.Empty);feedbackState.Information("story-result",string.Empty);
            LoadReadingPreferences20();ShowStoryPage();
        }
        private bool LocalStoryCanOpen20(R1Story selected)
        {
            localRecordsUnreadable20=false;var records=LocalRecords20("reading");var saved=LocalContentResume20.Story(selected,records?[selected.Id]);
            if(!localRecordsUnreadable20 && saved.State!=LocalResumeState20.Invalid && saved.State!=LocalResumeState20.Incompatible)return true;
            Begin(selected.Title);Paragraph(LocalContentResume20.UnavailableCaption(saved.State));FlowButton("StoryInvalidBack20","К историям",ShowStories);return false;
        }
        private void OfferPuzzleContinue20(JObject? records)
        {
            if(localRecordsUnreadable20) { Paragraph("Сохранённые решения пока недоступны. Записи не изменены.",14);return; }
            var latest=Catalogue.Puzzles.Select(item=>new { Item=item,Resume=LocalContentResume20.Puzzle(item,records?[item.Id]),Order=LocalContentResume20.Order(records?[item.Id]) })
                .Where(x=>x.Resume.State==LocalResumeState20.Ready && PuzzleHelp21.Read(records?[x.Item.Id]).CanSave).OrderByDescending(x=>x.Order).ThenBy(x=>x.Item.Id,StringComparer.Ordinal).FirstOrDefault();
            if(latest==null)return;
            FlowCard("ContinuePuzzle20","Продолжить: "+latest.Item.Title,"Черновик сохранён · без сетевой награды",()=>ContinuePuzzle20(latest.Item));
            string type35 = latest.Item.Type, level35 = latest.Item.Difficulty;
            Func<bool> browseView35 = CaptureSocialView(false); var browseOwner35 = local;
            FlowButton("BrowsePuzzleCatalog35", "Выбрать другую задачу · " + PuzzleTypeName(type35) + " · " + PuzzleDifficultyName(level35), () =>
            {
                // Browse the existing public group without writing an adaptation choice or replacing a saved answer.
                if (!browseView35() || !ReferenceEquals(browseOwner35, local)) return;
                puzzleTypeFilter = type35; puzzleDifficultyFilter = level35; ShowPuzzles();
            });
        }
        private void ContinuePuzzle20(R1Puzzle selected)
        {
            localRecordsUnreadable20=false;var records=LocalRecords20("puzzles");var resume=LocalContentResume20.Puzzle(selected,records?[selected.Id]);
            if(localRecordsUnreadable20 || resume.State!=LocalResumeState20.Ready) { ShowPuzzles();return; }
            if(!PuzzleHelp21.Read(records?[selected.Id]).CanSave) { PuzzleHelpUnavailable21(selected);return; }
            localResumePractice20=true;puzzle=selected;ticket=null;route.Clear();edges.Clear();sequence.Clear();hintCount=mistakes=0;
            personalAnswer=string.Empty;feedbackState.Information("puzzle",string.Empty);RestorePuzzleDraft();if(!RestorePuzzleHelp21())return;
            ShowPuzzle();scroll!.verticalNormalizedPosition=1;
        }
        private bool LocalPuzzleCanOpen20(R1Puzzle selected)
        {
            localRecordsUnreadable20=false;var records=LocalRecords20("puzzles");var saved=LocalContentResume20.Puzzle(selected,records?[selected.Id]);
            if(!localRecordsUnreadable20 && saved.State!=LocalResumeState20.Invalid && saved.State!=LocalResumeState20.Incompatible)
            {
                if(!PuzzleHelp21.Read(records?[selected.Id]).CanSave) { PuzzleHelpUnavailable21(selected);return false; }
                return true;
            }
            Begin(selected.Title);Paragraph(LocalContentResume20.UnavailableCaption(saved.State));FlowButton("PuzzleInvalidBack20","К задачам",ShowPuzzles);return false;
        }
        private string PuzzleProgress20(R1Puzzle item,JObject? records)
        {
            var saved=LocalContentResume20.Puzzle(item,records?[item.Id]);
            if((saved.State==LocalResumeState20.Ready || saved.State==LocalResumeState20.Completed) && !PuzzleHelp21.Read(records?[item.Id]).CanSave)
                return "Сохранённая помощь пока недоступна · запись оставлена без изменений";
            if(saved.State==LocalResumeState20.Completed)return "Решено · можно попрактиковаться";
            if(saved.State==LocalResumeState20.Ready)return "Есть черновик · продолжить";
            if(saved.State==LocalResumeState20.Missing)return "Ещё не решено";
            return LocalContentResume20.UnavailableCaption(saved.State);
        }
    }
}
