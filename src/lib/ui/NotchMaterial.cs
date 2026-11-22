// claude-notifier: «материал» поверхностей шторки — вместо плоских заливок на чёрном.
//  • Поверхность (карточка, строка, плашка): вертикальный градиент — чуть светлее сверху, будто свет падает
//    сверху; тонкий кант по краю — ярче вверху и гаснет к низу (в светлой теме — тёмный и едва заметный).
//  • Капсула-кнопка: основная — градиент цвета акцента и блик по верхнему краю; обычная — как поверхность.
//  • Полоска (лимиты, прогресс): заливка градиентом вдоль, лёгкий блик сверху; дорожка — утопленная.
//  • Точка статуса — с мягким свечением своего цвета.
//  • Край раскрытой шторки — едва заметный светлый кант: панель отделяется от тёмных обоев.
// Всё дешёвое: один градиент и один контур на элемент, без размытий и картинок.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ClaudeNotifier.Ui {
    public sealed partial class NotchView {
        // --- Цвета текста с контрастом WCAG AA ≥ 4,5:1 (проверено расчётом, coacoa/templates/ui_ux.md §5) ---
        // Приглушённый текст: тёмная #98989D (6,3:1), светлая #636366 (5,0:1 — прежний #86868B давал 3,0:1).
        Color MutedC { get { return Light ? Theme.Hex(0x636366) : theme.Muted; } }
        // Подсказки (часы, неактивные шаги, стрелки): тёмная #8E8E93 (5,5:1; было #6E6E73 — 3,6:1), светлая #636366.
        static Color HintC { get { return Light ? Theme.Hex(0x636366) : Theme.Hex(0x8E8E93); } }
        // Синяя кнопка под белый текст: #0066CC (5,6:1), наведение #0071E3 (4,7:1); прежний #0A84FF — 3,65:1.
        static Color ButtonBlue(bool hot) { return Theme.Hex(hot ? 0x0071E3 : 0x0066CC); }
        // Красный текст («Запретить»): тёмная #FF6961 (4,9:1), светлая #B3001B (4,9–6,0:1; было до 1,9:1).
        static Color DangerText { get { return Light ? Theme.Hex(0xB3001B) : Theme.Hex(0xFF6961); } }
        // Цвет статуса как цвет ТЕКСТА: в светлой теме — тёмные варианты (все ≥ 5:1), в тёмной — как точка статуса.
        static Color StateTextColor(string state) {
            if (!Light) return TrayDot.ColorFor(state);
            switch (state) {
                case "permission": case "alert": return Theme.Hex(0x8A4B00);
                case "error": case "stalled": return Theme.Hex(0xB3001B);
                case "working": return Theme.Hex(0x0058B0);
                case "waiting": return Theme.Hex(0x1A6B2C);
                default: return Theme.Hex(0x636366);
            }
        }

        static Color Shade(Color c, float k) {
            // k > 0 — светлее (к белому), k < 0 — темнее (к чёрному).
            return k >= 0 ? Draw.Mix(c, Color.FromArgb(c.A, 255, 255, 255), k) : Draw.Mix(c, Color.FromArgb(c.A, 0, 0, 0), -k);
        }

        // Поверхность: градиент сверху вниз и кант. lift — насколько «приподнята» (0 — карточка, 1 — плашка, кнопка).
        void Surface(Graphics g, RectangleF r, float radius, Color baseC, float lift) {
            if (r.Width < 2 || r.Height < 2) return;
            SmoothingMode sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            float top = Light ? 0.35f : 0.035f + 0.025f * lift, bottom = Light ? -0.015f : -0.025f;
            using (GraphicsPath p = Draw.Round(r, radius)) {
                RectangleF gr = new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2);
                using (LinearGradientBrush b = new LinearGradientBrush(gr, Shade(baseC, top), Shade(baseC, bottom), 90f)) g.FillPath(b, p);
            }
            // Кант: по внутреннему краю, ярче вверху (свет), к низу почти пропадает.
            RectangleF hr = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            using (GraphicsPath p = Draw.Round(hr, Math.Max(0.5f, radius - 0.5f)))
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(hr.X, hr.Y - 1, hr.Width, hr.Height + 2),
                Light ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb((int)(30 + 14 * lift), 255, 255, 255),
                Light ? Color.FromArgb(14, 0, 0, 0) : Color.FromArgb(6, 255, 255, 255), 90f))
            using (Pen pen = new Pen(lb, 1f)) g.DrawPath(pen, p);
            g.SmoothingMode = sm;
        }

        // Капсула-кнопка: основная (цвет акцента) — градиент и блик сверху; иначе — приподнятая поверхность.
        void PillSurface(Graphics g, RectangleF r, Color fill, bool accent) {
            if (!accent) { Surface(g, r, r.Height / 2f, fill, 1f); return; }
            SmoothingMode sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Draw.Round(r, r.Height / 2f)) {
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Shade(fill, 0.14f), Shade(fill, -0.08f), 90f)) g.FillPath(b, p);
                // Блик: светлая полоса по верхней половине, гаснет к середине.
                RectangleF hi = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height * 0.55f);
                Region old = g.Clip; g.SetClip(p, CombineMode.Intersect);
                using (LinearGradientBrush hb = new LinearGradientBrush(new RectangleF(hi.X, hi.Y - 1, hi.Width, hi.Height + 2), Color.FromArgb(46, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    g.FillRectangle(hb, hi);
                g.Clip = old; old.Dispose();
            }
            RectangleF hr = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            using (GraphicsPath p = Draw.Round(hr, hr.Height / 2f))
            using (Pen pen = new Pen(Color.FromArgb(60, 255, 255, 255), 1f)) g.DrawPath(pen, p);
            g.SmoothingMode = sm;
        }

        // Полоска: утопленная дорожка и заливка градиентом вдоль (от цвета к чуть более светлому) с бликом сверху.
        void BarSurface(Graphics g, RectangleF track, RectangleF fill, Color c) {
            SmoothingMode sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            float rad = track.Height / 2f;
            using (GraphicsPath p = Draw.Round(track, rad)) {
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(track.X, track.Y - 1, track.Width, track.Height + 2),
                    Pal(0x121214), Pal(0x2A2A2E), 90f)) g.FillPath(b, p);   // Pal — в светлой теме дорожка светлая
            }
            if (fill.Width > 0.5f) {
                using (GraphicsPath p = Draw.Round(fill, Math.Min(rad, fill.Width / 2f))) {
                    using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(fill.X - 1, fill.Y, fill.Width + 2, fill.Height), Shade(c, -0.06f), Shade(c, 0.18f), 0f)) g.FillPath(b, p);
                    Region old = g.Clip; g.SetClip(p, CombineMode.Intersect);
                    using (SolidBrush hi = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) g.FillRectangle(hi, fill.X, fill.Y, fill.Width, fill.Height * 0.45f);
                    g.Clip = old; old.Dispose();
                }
            }
            g.SmoothingMode = sm;
        }

        // Точка статуса со свечением своего цвета.
        static void GlowDot(Graphics g, float cx, float cy, float d, Color c) {
            SmoothingMode sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            float gr = d * 1.25f;
            using (GraphicsPath gp = new GraphicsPath()) {
                gp.AddEllipse(cx - gr, cy - gr, gr * 2, gr * 2);
                using (PathGradientBrush pg = new PathGradientBrush(gp)) {
                    pg.CenterColor = Color.FromArgb(90, c); pg.SurroundColors = new Color[] { Color.FromArgb(0, c) };
                    g.FillPath(pg, gp);
                }
            }
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
            using (SolidBrush hl = new SolidBrush(Color.FromArgb(80, 255, 255, 255))) g.FillEllipse(hl, cx - d * 0.28f, cy - d * 0.36f, d * 0.4f, d * 0.3f);
            g.SmoothingMode = sm;
        }

        // Пустой блок «Другие» (R-6): вместо серой строки — маскот. Сеансов нет — спит в облачке «z» и дышит
        // (кадры — по месту маскота, как у остальных); поиск ничего не нашёл — озирается по сторонам.
        void PaintOthersEmpty(Graphics g, Rectangle r, bool searching) {
            float ms = Math.Max(theme.S(36), Math.Min(theme.S(60), r.Height * 0.38f));
            float textH = theme.S(40);
            float top = r.Y + (r.Height - ms - textH) / 2f;
            RectangleF mr = new RectangleF(r.X + r.Width / 2f - ms * 0.65f, top, ms * 1.3f, ms);
            if (!searching) PaintFace(g, mr, null, false);   // спит; место маскота — в faceRects: дыхание и «z» анимируются
            else {
                RectangleF fr = mr; fr.Offset(origin.X, origin.Y); faceRects.Add(fr);
                CatMood md = new CatMood { HasLook = true, LookW = 1f, LookY = 0.1f };
                md.LookX = Animate ? (float)Math.Sin(T * 1.6) : 0.6f;   // озирается
                md.Brow = 0.5f;
                try { Mascot.PaintKind(g, mr, Mascot.For(null), "waiting", T, 2, Animate, md); } catch { }
            }
            int ty = (int)(mr.Bottom + theme.S(6));
            TextRenderer.DrawText(g, searching ? "Ничего не найдено" : "Других сеансов нет", fBold, new Rectangle(r.X, ty, r.Width, theme.S(20)), Pal(0xE5E5EA),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, searching ? "Сотрите поиск — Esc" : "Откройте Claude Code в другой папке — сеанс появится здесь", fSmall,
                new Rectangle(r.X + theme.S(12), ty + theme.S(20), r.Width - theme.S(24), theme.S(18)), MutedC,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        // Край раскрытой шторки — тонкий светлый кант (сверху его нет: шторка выходит из края экрана).
        void PaintNotchRim(Graphics g, GraphicsPath shape, RectangleF s) {
            if (Light) return;
            SmoothingMode sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(s.X, s.Y - 1, s.Width, s.Height + 2), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(34, 255, 255, 255), 90f))
            using (Pen pen = new Pen(lb, 1f)) g.DrawPath(pen, shape);
            g.SmoothingMode = sm;
        }
    }
}
