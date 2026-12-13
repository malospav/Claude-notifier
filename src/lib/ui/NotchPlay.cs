// claude-notifier: главный маскот шторки (тот, что слева в свёрнутой, и крупный на карточке в раскрытой).
//  • Решение прямо у маскота: ждёт разрешения — щелчок по нему показывает кнопки ответа посередине свёрнутой
//    шторки (Разрешить / Всегда / Запретить), не раскрывая её. Запрос пришёл уведомлением в шторку — кнопки сразу.
//  • Подсказка при наведении: что он сейчас делает (NotchItem.Hint от трея).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ClaudeNotifier.Ui {
    public sealed partial class NotchView {
        public static double QuickSeconds = 8;        // сколько висят кнопки решения у маскота

        string playId;                 // сеанс главного маскота ("" — сеансов нет)
        bool playActive;
        // Кнопки решения у маскота.
        string quickId;
        DateTime quickUntil = DateTime.MinValue;

        static double Since(DateTime at) { return at == DateTime.MinValue ? double.MaxValue : (DateTime.UtcNow - at).TotalSeconds; }

        public bool QuickActive { get { return quickId != null && DateTime.UtcNow < quickUntil; } }

        // Рисует главного маскота: место для щелчка, подсказка.
        void PaintPlayFace(Graphics g, RectangleF r, NotchItem it, CatMood md, int seed) {
            playId = it != null ? it.Id : "";
            Rectangle hr = Rectangle.Round(RectangleF.Inflate(r, -r.Width * 0.12f, -r.Height * 0.04f));
            Hit(hr, "mascot");
            string tip = it == null ? "Сеансов нет — спит" : !string.IsNullOrEmpty(it.Hint) ? it.Hint : it.StateText;
            if (!string.IsNullOrEmpty(tip)) { Rectangle tr = hr; tr.Offset(origin); tips.Insert(0, new KeyValuePair<Rectangle, string>(tr, tip)); }
            DrawMascot(g, r, it, it != null ? it.State : "none", seed, md, MotionFor(it));
        }

        // Уведомление прямо в шторке: запрос разрешения — кнопки решения у маскота сразу, без щелчка.
        string pendingQuick;
        DateTime pendingQuickAt = DateTime.MinValue;

        public void ShowQuick(string id) {
            if (Expanded) return;
            pendingQuick = id; pendingQuickAt = DateTime.UtcNow;   // сеанс в шторке может ещё не обновиться — дождёмся
            TryPendingQuick();
        }

        // Из SetItems: запрос пришёл раньше, чем сеанс в шторке стал «ждёт разрешения».
        void TryPendingQuick() {
            if (pendingQuick == null) return;
            if ((DateTime.UtcNow - pendingQuickAt).TotalSeconds > 10 || Expanded) { pendingQuick = null; return; }
            string id = pendingQuick;
            foreach (NotchItem x in items) {
                if (x.Id != id || x.State != "permission" || x.Actions.Length == 0) continue;
                quickId = id; quickUntil = DateTime.UtcNow.AddSeconds(QuickSeconds * 1.5);
                pendingQuick = null;
                EventHandler h = CollapsedResize; if (h != null) h(this, EventArgs.Empty);
                Invalidate();
            }
        }

        // Щелчок по главному маскоту: ждёт разрешения — кнопки решения (повторный щелчок их убирает).
        void MascotClick() {
            NotchItem it = null;
            if (playId == null) { it = Expanded ? Selected : Main(); playId = it != null ? it.Id : ""; }   // ещё не рисовали
            else foreach (NotchItem x in items) if (x.Id == playId) it = x;
            if (it == null || Expanded || it.State != "permission" || it.Actions.Length == 0) return;
            if (QuickActive && quickId == it.Id) { quickId = null; Invalidate(); return; }
            quickId = it.Id; quickUntil = DateTime.UtcNow.AddSeconds(QuickSeconds);
            EventHandler h = CollapsedResize; if (h != null) h(this, EventArgs.Empty);
            Invalidate();
        }

        // Кадр (из AnimTick): кнопки решения у маскота истекли — убрать. true — шторку надо перерисовать целиком.
        bool PlayTick() {
            bool busy = false;
            if (quickId != null && DateTime.UtcNow >= quickUntil) { quickId = null; EventHandler h = CollapsedResize; if (h != null) h(this, EventArgs.Empty); busy = true; }
            if (QuickActive) busy = true;
            if (busy) { playActive = true; return true; }
            if (playActive) { playActive = false; UpdateTimer(); Invalidate(); }
            return false;
        }

        // Кнопки решения посередине свёрнутой шторки. Возвращает занятую область (или пусто).
        Rectangle PaintQuick(Graphics g, int h, int left) {
            NotchItem it = null;
            if (QuickActive) foreach (NotchItem q in items) if (q.Id == quickId) it = q;
            if (it == null || it.State != "permission" || it.Actions.Length == 0) return Rectangle.Empty;
            int bh = Math.Min(h - theme.S(6), theme.S(24)), x0 = left, y = (h - bh) / 2;
            int x = x0, right = lay.Width - theme.S(16);
            foreach (string a in it.Actions) {
                string[] p = a.Split('|');
                string id = p[0], text = p.Length > 1 ? p[1] : p[0], style = p.Length > 2 ? p[2] : "secondary";
                int bw = TextRenderer.MeasureText(text, fBold).Width + theme.S(18);
                if (x + bw > right) break;
                Rectangle br = new Rectangle(x, y, bw, bh);
                PaintPill(g, br, text, style, "qact:" + id);
                Hit(br, "qact:" + id);
                x += bw + theme.S(5);
            }
            return x > x0 ? new Rectangle(x0, y, x - x0, bh) : Rectangle.Empty;
        }

        // Ширина, которую просят кнопки решения (свёрнутой нужно место).
        public int QuickWidth {
            get {
                NotchItem it = null;
                if (QuickActive) foreach (NotchItem x in items) if (x.Id == quickId) it = x;
                if (it == null || fBold == null) return 0;
                int w = 0;
                foreach (string a in it.Actions) { string[] p = a.Split('|'); w += TextRenderer.MeasureText(p.Length > 1 ? p[1] : p[0], fBold).Width + theme.S(23); }
                return w;
            }
        }

        // Щелчок по кнопке решения у маскота — ответ сеансу маскота, кнопки убираются.
        void QuickAnswer(string action, Point p) {
            string id = quickId;
            MarkSent(action);
            quickId = null;
            EventHandler h0 = CollapsedResize; if (h0 != null) h0(this, EventArgs.Empty);
            Invalidate();
            EventHandler<NotchEventArgs> h = Command;
            if (id != null && h != null) h(this, new NotchEventArgs("action", id, action, p));
        }
    }
}
