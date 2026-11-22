// claude-notifier: мелочи, из которых складывается «дорогое» ощущение шторки.
//  • Подсказка — своя, в стиле шторки, а не серый системный ToolTip: тёмная капсула с тенью и кантом под значком
//    (или над ним, если внизу нет места). Появляется через 0,4 с — проявляется и чуть подъезжает к месту; гаснет
//    быстро. Повели мышью к соседней кнопке, пока подсказка видна — следующая сразу, без новой задержки.
//  • Смена текста (статус сеанса, заголовок): не щелчок, а перетекание — старый текст уходит вверх и гаснет,
//    новый проявляется снизу (~0,28 с).
// «Меньше движения» в Windows — подсказка сразу, текст меняется без перетекания.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ClaudeNotifier.Ui {
    public sealed partial class NotchView {
        string tipText, tipOutText;
        Rectangle tipAnchor, tipOutAnchor;          // координаты окна
        DateTime tipAt = DateTime.MinValue, tipOutAt = DateTime.MinValue;
        const double TipDelay = 0.4, TipIn = 0.16, TipOut = 0.12;

        // Для тестов: текст видимой подсказки (или null).
        public string TipShown { get { return tipText != null && (DateTime.UtcNow - tipAt).TotalSeconds >= TipDelay ? tipText : null; } }

        bool TipVisible { get { return tipText != null && (DateTime.UtcNow - tipAt).TotalSeconds >= TipDelay; } }

        void SetTip(string text, Rectangle anchor) {
            if (text == tipText && anchor == tipAnchor) return;
            bool was = TipVisible;
            if (was && Animate) { tipOutText = tipText; tipOutAnchor = tipAnchor; tipOutAt = DateTime.UtcNow; }
            tipText = text; tipAnchor = anchor;
            // Подсказка уже была видна — следующая без задержки (как в системе: «повторный показ»).
            tipAt = text == null ? DateTime.MinValue : (was || !Animate ? DateTime.UtcNow.AddSeconds(-TipDelay - (Animate ? 0 : TipIn)) : DateTime.UtcNow);
            WakeUi(); Invalidate();
        }

        void PaintTips(Graphics g, RectangleF shape) {
            if (tipOutText != null) {
                double t = (DateTime.UtcNow - tipOutAt).TotalSeconds / TipOut;
                if (t >= 1 || tipOutText == tipText) tipOutText = null;
                else { DrawTip(g, shape, tipOutText, tipOutAnchor, 1f - (float)t, 0f); WakeUi(); }
            }
            if (tipText == null) return;
            double age = (DateTime.UtcNow - tipAt).TotalSeconds - TipDelay;
            if (age < 0) { WakeUi(); return; }   // ждём задержку — кадр по таймеру, не по движению мыши
            float k = Animate ? (float)Math.Min(1.0, age / TipIn) : 1f;
            if (k < 1f) WakeUi();
            float e = EaseOut(k);
            DrawTip(g, shape, tipText, tipAnchor, e, 1f - e);
        }

        void DrawTip(Graphics g, RectangleF s, string text, Rectangle a, float alpha, float rise) {
            if (alpha <= 0.01f) return;
            Size ts = TextRenderer.MeasureText(text, fSmall);
            int padX = theme.S(10), h = ts.Height + theme.S(10), gap = theme.S(6), edge = theme.S(8);
            int w = Math.Min(ts.Width + padX * 2, (int)s.Width - edge * 2);
            float x = Math.Max(s.Left + edge, Math.Min(s.Right - edge - w, a.X + a.Width / 2f - w / 2f));
            float y = a.Bottom + gap;
            bool above = y + h > s.Bottom - edge;
            if (above) y = a.Y - gap - h;
            y += (above ? 1 : -1) * rise * theme.S(5);   // подъезжает к месту от кнопки
            RectangleF r = new RectangleF((float)Math.Round(x), (float)Math.Round(y), w, h);
            float rad = h / 2f;
            SmoothingMode sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            Draw.Shadow(g, new RectangleF(r.X, r.Y + theme.S(2), r.Width, r.Height), rad, (int)(Light ? 40 * alpha : 110 * alpha));
            Color baseC = Light ? Color.FromArgb(255, 255, 255) : Theme.Hex(0x2C2C2E);
            using (GraphicsPath p = Draw.Round(r, rad)) {
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2),
                    Color.FromArgb((int)(250 * alpha), Shade(baseC, Light ? 0f : 0.05f)), Color.FromArgb((int)(250 * alpha), Shade(baseC, -0.03f)), 90f))
                    g.FillPath(b, p);
            }
            RectangleF hr = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            using (GraphicsPath p = Draw.Round(hr, rad - 0.5f))
            using (Pen pen = new Pen(Light ? Color.FromArgb((int)(30 * alpha), 0, 0, 0) : Color.FromArgb((int)(40 * alpha), 255, 255, 255), 1f)) g.DrawPath(pen, p);
            g.SmoothingMode = sm;
            TextRenderer.DrawFaded(g, text, fSmall, Rectangle.Round(r), Light ? Color.FromArgb(28, 28, 30) : Theme.Hex(0xF2F2F7),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis, alpha);
        }

        // --- Перетекание текста ---
        sealed class TextSwap { public string Cur, Prev; public DateTime At = DateTime.MinValue; }
        readonly Dictionary<string, TextSwap> swaps = new Dictionary<string, TextSwap>();
        const double SwapTime = 0.28;

        // Текст в слоте key: сменился — старый уходит вверх и гаснет, новый проявляется снизу.
        void SwapText(Graphics g, string key, string text, Font f, Rectangle r, Color c, TextFormatFlags fl) {
            TextSwap s;
            if (!swaps.TryGetValue(key, out s)) { s = new TextSwap { Cur = text }; swaps[key] = s; }
            else if (s.Cur != text) {
                if (Animate && Expanded) { s.Prev = s.Cur; s.At = DateTime.UtcNow; }
                s.Cur = text;
            }
            double t = s.Prev == null ? 1 : (DateTime.UtcNow - s.At).TotalSeconds / SwapTime;
            if (t >= 1) { s.Prev = null; TextRenderer.DrawText(g, text, f, r, c, fl); return; }
            WakeUi();
            float k = EaseOut((float)t), d = theme.S(6);
            Graphics gr = g;
            TextRenderer.DrawFaded(gr, s.Prev, f, new Rectangle(r.X, r.Y - (int)Math.Round(d * k), r.Width, r.Height), c, fl, 1f - Math.Min(1f, k * 1.4f));
            TextRenderer.DrawFaded(gr, text, f, new Rectangle(r.X, r.Y + (int)Math.Round(d * (1 - k)), r.Width, r.Height), c, fl, k);
        }
    }
}
