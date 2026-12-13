// claude-notifier: маскот Claude — единственный маскот шторки. Пиксельный Clawd, как в Claude Code, только
// аккуратнее: тельце со скруглёнными углами и объёмом (светлая кромка сверху, тень снизу), глаза с бликом,
// лёгкий румянец, ручки и четыре ножки. Сетка 19×16; у каждого сеанса свой цвет (Seed → палитра).
// Состояние видно сразу — по глазам и пиксельному значку над головой:
//   working    — ножки шагают, глаза бегают по строкам, над головой бегут точки «…»;
//   ask        — ждёт вас (вопрос в конце ответа): машет ручкой, белый значок «?»;
//   permission — ждёт разрешения: большие глаза, машет, оранжевый значок «!»;
//   waiting    — готово: глаза «^ ^», иногда подпрыгивает от радости;
//   error      — глаза «x», вздрагивает, красный значок «!»;
//   none / stalled — спит: глаза закрыты, улетают «z».
// Из CatMood берутся взгляд (сдвиг глаз на пиксель), «машет» и переопределение глаз.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ClaudeNotifier.Ui {
    public static class ClaudeMascot {
        // Цвета сеансов: первый — фирменный коралловый Claude, дальше — мягкие, различимые на тёмном и светлом фоне.
        public static readonly Color[] Palette = {
            Color.FromArgb(0xD9, 0x77, 0x57), Color.FromArgb(0xE5, 0xA2, 0x3C), Color.FromArgb(0x4F, 0xB2, 0x9C), Color.FromArgb(0x6A, 0x8D, 0xF0),
            Color.FromArgb(0xA7, 0x7B, 0xE3), Color.FromArgb(0xE2, 0x78, 0xA6), Color.FromArgb(0x78, 0xBC, 0x55), Color.FromArgb(0x47, 0xB5, 0xD9)
        };
        public static Color ColorFor(int seed) { return Palette[((seed % Palette.Length) + Palette.Length) % Palette.Length]; }

        const int GW = 19, GH = 16;   // сетка спрайта
        const int BX = 3, BW = 12, BH = 8, TOP = 5;   // тельце: x 3..14, строки 5..12; ножки 13..14; тень — 15

        // Пиксельные значки.
        static readonly string[] GQ = { ".##.", "#..#", "..#.", "....", "..#." };
        static readonly string[] GE = { "##", "##", "##", "..", "##" };
        static readonly string[] GZ = { "####", "..#.", ".#..", "####" };

        static Color Mix(Color a, Color b, float k) {
            k = Math.Max(0f, Math.Min(1f, k));
            return Color.FromArgb(a.A, (int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
        }

        public static void Paint(Graphics g, RectangleF r, string state, float t, int seed, bool animate, CatMood mood) {
            if (r.Width < 2 || r.Height < 2) return;
            SmoothingMode sm = g.SmoothingMode;
            PixelOffsetMode pm = g.PixelOffsetMode;
            try { Draw(g, r, state ?? "none", animate ? t : 0f, seed, mood); }
            finally { g.SmoothingMode = sm; g.PixelOffsetMode = pm; }
        }

        static void Draw(Graphics g, RectangleF r, string state, float t, int seed, CatMood m) {
            Color body = ColorFor(seed);
            // Пиксель спрайта — целое число экранных пикселей, когда помещается: так края чёткие.
            float u = Math.Min(r.Width / GW, r.Height / GH);
            if (u >= 2f) u = (float)Math.Floor(u);
            float ox = (float)Math.Round(r.X + (r.Width - GW * u) / 2f + u * 0.5f), oy = (float)Math.Round(r.Y + (r.Height - GH * u) / 2f);
            float ph = (seed % 13) * 0.77f;   // свой ритм у каждого

            bool ask = m != null && m.Asks && state == "waiting";
            string st = ask ? "ask" : state;
            bool sleep = st == "none" || st == "stalled";
            bool work = st == "working";
            bool calls = st == "ask" || st == "permission";

            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            // Движение — целыми пикселями спрайта.
            int step = work ? (int)Math.Floor(t * 6 + ph) & 1 : 0;   // шаг: пары ножек по очереди
            int bob = 0, jx = 0;
            if (work) bob = 0;
            else if (calls) bob = Math.Sin(t * 3.2 + ph) > 0.5 ? 1 : 0;   // привстаёт, зовёт
            else if (st == "waiting") { float k = (t + ph) % 3.6f; bob = k < 0.16f ? 1 : k < 0.32f ? 2 : k < 0.48f ? 1 : 0; }   // подпрыгнул от радости
            else if (st == "error") { float k = (t + ph) % 2.4f; jx = k < 0.08f ? -1 : k < 0.16f ? 1 : k < 0.24f ? -1 : 0; }   // вздрогнул
            int by = TOP - bob;

            Color ink = Color.FromArgb(0x1A, 0x14, 0x12);
            using (SolidBrush b = new SolidBrush(body))
            using (SolidBrush hi = new SolidBrush(Mix(body, Color.White, 0.28f)))
            using (SolidBrush lo = new SolidBrush(Mix(body, Color.Black, 0.16f)))
            using (SolidBrush leg = new SolidBrush(Mix(body, Color.Black, 0.3f)))
            using (SolidBrush eb = new SolidBrush(ink))
            using (SolidBrush glint = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
            using (SolidBrush blush = new SolidBrush(Mix(body, Color.FromArgb(0xFF, 0x8F, 0xA8), 0.55f))) {
                Action<Brush, int, int, int, int> px = (br, x, y, w, h) => {
                    if (w > 0 && h > 0) g.FillRectangle(br, ox + (x + jx) * u, oy + y * u, w * u, h * u);
                };

                // Тень — сжимается, когда подпрыгнул.
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(bob > 1 ? 30 : 48, 0, 0, 0))) px(sh, 4 + bob, 15, 10 - bob * 2, 1);

                // Ножки: 5, 7 | 10, 12 — по две клетки под тельцем; шагает — пары по очереди поджимаются; прыгает — вместе с ним.
                int[] lx = { 5, 7, 10, 12 };
                for (int i = 0; i < 4; i++) {
                    int lift = work && (i & 1) == step ? 1 : 0;
                    px(leg, lx[i], by + BH, 1, 2 - lift);
                }

                // Ручки: левая сбоку; правая машет, когда зовёт.
                float wave = m != null ? m.Wave : 0f;
                if (calls) wave = Math.Max(wave, 0.6f);
                px(b, 1, by + 3, 2, 2); px(lo, 1, by + 4, 2, 1);
                if (wave >= 0.3f) {
                    bool up = Math.Sin(t * 8 + ph) > -0.2;
                    if (up) { px(b, 15, by + 1, 2, 2); px(b, 16, by, 1, 1); }
                    else { px(b, 15, by + 2, 2, 2); px(b, 17, by + 1, 1, 1); }
                } else { px(b, 15, by + 3, 2, 2); px(lo, 15, by + 4, 2, 1); }

                // Тельце со скруглёнными углами: светлая кромка сверху, тень снизу.
                px(b, BX + 1, by, BW - 2, BH);
                px(b, BX, by + 1, BW, BH - 2);
                px(hi, BX + 1, by, BW - 2, 1);
                px(hi, BX, by + 1, 1, 2);
                px(glint, BX + 1, by + 1, 2, 1);
                px(lo, BX + 1, by + BH - 1, BW - 2, 1);
                px(lo, BX + BW - 1, by + BH - 3, 1, 2);

                // Глаза: левый 5..6, правый 11..12.
                string eyes = m != null && m.EyesOverride != null ? m.EyesOverride : null;
                if (eyes == null) {
                    if (sleep) eyes = "closed";
                    else if (st == "waiting") eyes = "happy";
                    else if (st == "error") eyes = "x";
                    else if (st == "permission") eyes = "wide";
                }
                if (eyes == "spiral" || eyes == "sad") eyes = "x";
                if (eyes == "smile") eyes = "happy";
                if (eyes == "squint") eyes = null;
                if ((eyes == null || eyes == "wide") && ((t + ph * 1.7f) % 4.3f) < 0.13f) eyes = "closed";   // моргает

                // Взгляд — сдвиг на пиксель; работает — «читает» строки; иногда оглядывается сам.
                int dx = 0;
                if (m != null && m.HasLook) dx = m.LookX * m.LookW > 0.35f ? 1 : m.LookX * m.LookW < -0.35f ? -1 : 0;
                else if (work) { double s = Math.Sin(t * 1.3 + ph); dx = s > 0.3 ? 1 : s < -0.3 ? -1 : 0; }
                else if (!sleep) { float k = (t * 0.5f + ph) % 7f; dx = k < 0.5f ? -1 : (k > 3.5f && k < 4f) ? 1 : 0; }

                int[] ex = { 5, 11 };
                for (int s = 0; s < 2; s++) {
                    int x = ex[s];
                    switch (eyes) {
                        case "closed":
                            px(eb, x, by + 4, 2, 1);
                            break;
                        case "happy":
                            px(eb, x - 1, by + 4, 1, 1); px(eb, x, by + 3, 2, 1); px(eb, x + 2, by + 4, 1, 1);
                            break;
                        case "x": {
                            int xx = s == 0 ? x - 1 : x;
                            px(eb, xx, by + 2, 1, 1); px(eb, xx + 2, by + 2, 1, 1); px(eb, xx + 1, by + 3, 1, 1); px(eb, xx, by + 4, 1, 1); px(eb, xx + 2, by + 4, 1, 1);
                            break;
                        }
                        case "wide":
                            px(eb, x + dx, by + 1, 2, 4);
                            px(glint, x + dx + 1, by + 1, 1, 1);
                            break;
                        default:
                            px(eb, x + dx, by + 2, 2, 3);
                            px(glint, x + dx + 1, by + 2, 1, 1);
                            break;
                    }
                }

                // Румянец.
                if (!sleep && eyes != "x") { px(blush, 4, by + 5, 2, 1); px(blush, 12, by + 5, 2, 1); }

                // Работает — над головой по очереди загораются три точки.
                if (work) {
                    int lit = (int)Math.Floor(t * 3 + ph) % 4;
                    for (int i = 0; i < 3; i++)
                        using (SolidBrush db = new SolidBrush(Color.FromArgb(i == lit ? 235 : 80, 236, 236, 240))) px(db, 13 + i * 2, 2, 1, 1);
                }

                // Значок над головой: «?» — вопрос к вам, «!» — разрешение или ошибка, «z» — спит.
                string[] glyph = st == "ask" ? GQ : (st == "permission" || st == "error") ? GE : sleep ? GZ : null;
                if (glyph != null) {
                    if (sleep) {
                        // «z» улетает вверх и тает.
                        float drift = (float)((t * 0.5 + ph) % 1.0);
                        int gy = 2 - (int)Math.Floor(drift * 3), gx = 14 + (int)Math.Floor(drift * 2);
                        using (SolidBrush zb = new SolidBrush(Color.FromArgb((int)(230 * (1 - drift * 0.8f)), 210, 210, 222))) Glyph(px, zb, glyph, gx, gy);
                    } else {
                        // Знак над правым плечом, выше машущей ручки; тёмная обводка — виден и на светлом фоне.
                        int gy = 0;
                        int gx = glyph[0].Length == 2 ? 17 : 15;
                        Color mc = st == "error" ? Color.FromArgb(0xFF, 0x5F, 0x57) : st == "permission" ? Color.FromArgb(0xFF, 0x9F, 0x0A) : Color.FromArgb(0xF4, 0xF4, 0xF7);
                        using (SolidBrush ob = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                        using (SolidBrush mb = new SolidBrush(mc)) {
                            Glyph(px, ob, glyph, gx + 1, gy + 1);
                            Glyph(px, mb, glyph, gx, gy);
                        }
                    }
                }
            }
        }

        static void Glyph(Action<Brush, int, int, int, int> px, Brush br, string[] glyph, int x, int y) {
            for (int row = 0; row < glyph.Length; row++)
                for (int col = 0; col < glyph[row].Length; col++)
                    if (glyph[row][col] == '#') px(br, x + col, y + row, 1, 1);
        }
    }
}
