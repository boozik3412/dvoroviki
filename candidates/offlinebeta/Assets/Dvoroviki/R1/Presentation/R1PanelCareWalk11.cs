#nullable enable
using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private Button CareWalkButton(string name, string caption, Func<bool> currentAndAllowed, Action action, bool primary = false)
        {
            CareWalkActionGate? gate = null;
            Button button = ActionButton(name, caption, () => gate?.InvokeIfAllowed(action));
            gate = button.gameObject.AddComponent<CareWalkActionGate>();
            gate.Bind(button, () => !busy && currentAndAllowed());
            button.GetComponent<LayoutElement>().minHeight = (primary ? 76 : 60) * scale;
            if (primary) button.GetComponent<Image>().color = new Color32(28, 96, 128, 255);
            return button;
        }
        private void CareMeter(string name, string caption, long? value, bool current, Color color)
        {
            Image card = Image(name, content!, new Color32(25, 55, 85, 255)); card.raycastTarget = false;
            card.gameObject.AddComponent<CareNeedMeter>().Bind(caption, value, current, font!, scale, color);
        }
        private static void RequireWalkView(Func<bool> current)
        { if (!current()) throw new SocialContextExpiredException(); }
        private async Task AwaitWalkAction(Func<bool> current, Func<Task> operation)
        {
            RequireWalkView(current);
            try { await operation(); }
            catch { RequireWalkView(current); throw; }
            RequireWalkView(current);
        }
        private async Task<T> AwaitWalkReply<T>(Func<bool> current, Func<Task<T>> operation)
        {
            RequireWalkView(current);
            T result;
            try { result = await operation(); }
            catch { RequireWalkView(current); throw; }
            RequireWalkView(current); return result;
        }
        private static string WalkReceiptCaption(string status, string reward) => status switch
        {
            "pending_review" => "Измерение сохранено и ждёт проверки. Начисление пока не подтверждено.",
            "rejected" => "Проверка завершена без зачёта. Сохранённый результат не потерян.",
            "accepted" => reward == "granted" ? "Измеренный результат и начисление подтверждены. Повторной награды не будет." :
                "Измеренный результат подтверждён. Дополнительное начисление не подтверждено.",
            "partial" => "Подтверждена только принятая часть измерения; разрывы не заполняются.",
            _ => "Результат сохранён. Его итог пока не удалось подтвердить."
        };
    }
}
