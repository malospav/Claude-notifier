// claude-notifier: маскот Claude — единственный маскот шторки. Квадратное тельце с ручками по бокам и четырьмя
// ножками, глаза-капельки с бликом, румянец. У каждого сеанса свой цвет (Seed → палитра), по статусу — выражение:
//   working    — сосредоточен, глаза бегают по строкам, ножки перебирают;
//   ask        — ждёт вас (вопрос в конце ответа): брови вверх, машет ручкой, над головой «?»;
//   permission — ждёт разрешения: круглые глаза, машет, «!»;
//   waiting    — готово: довольные «^ ^», улыбка, спокойно дышит;
//   error      — расстроен: грустные глаза, уголки рта вниз;
//   none / stalled — спит: глаза закрыты, «z».
// Мимика из CatMood (взгляд, «улыбка», «круглые глаза», машет) — поверх.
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

        static Color Mix(Color a, Color b, float k) {
            k = Math.Max(0f, Math.Min(1f, k));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * k), (int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
        }

        static GraphicsPath Round(RectangleF r, float rad) {
            GraphicsPath p = new GraphicsPath();
            rad = Math.Max(0.01f, Math.Min(rad, Math.Min(r.Width, r.Height) / 2f));
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void RightArm(Graphics g, Brush b, RectangleF br, float armY, float armW, float armH, float u, float wave) {
            GraphicsState gs = g.Save();
            float px = br.Right - u * 0.5f, py = armY + armH * 0.5f;
            g.TranslateTransform(px, py);
            g.RotateTransform(-95f * wave);
            using (GraphicsPath ap = Round(new RectangleF(-armW * 0.1f, -armH * 0.5f, armW * 1.12f, armH), u * 0.75f)) g.FillPath(b, ap);
            g.Restore(gs);
        }

        public static void Paint(Graphics g, RectangleF r, string state, float t, int seed, bool animate, CatMood mood) {
            if (r.Width < 2 || r.Height < 2) return;
            SmoothingMode sm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try { Draw(g, r, state ?? "none", animate ? t : 0f, seed, mood); }
            finally { g.SmoothingMode = sm; }
        }

        static void Draw(Graphics g, RectangleF r, string state, float t, int seed, CatMood m) {
            Color body = ColorFor(seed);
            float u = Math.Min(r.Width / 14f, r.Height / 10.2f);
            float cx = r.X + r.Width / 2f, ground = r.Bottom - u * 0.5f;
            float ph = (seed % 13) * 0.77f;   // свой ритм у каждого
            bool ask = m != null && m.Asks && state == "waiting";
            string st = ask ? "ask" : state;
            bool sleep = st == "none" || st == "stalled";
            bool work = st == "working";
            bool calls = st == "ask" || st == "permission";

            // Движение: дыхание, у работающего — подпрыгивает в такт шагам; у зовущего — привстаёт.
            float breath = (float)Math.Sin(t * (sleep ? 1.4 : 2.2) + ph);
            float bob = work ? (float)Math.Abs(Math.Sin(t * 7.5 + ph)) * 0.35f * u : 0f;
            if (calls) bob = (float)Math.Max(0, Math.Sin(t * 3.2 + ph)) * 0.45f * u;
            float sq = 1f + 0.025f * breath;

            // Тень.
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(55, 0, 0, 0)))
                g.FillEllipse(sh, cx - u * 4.6f, ground - u * 0.35f, u * 9.2f, u * 0.8f);

            // Ножки: две пары; работает — перебирает (поднимает по очереди).
            float[] legX = { -3.55f, -2.05f, 0.95f, 2.45f };
            float legH = u * 2.2f, legW = u * 1.1f;
            using (SolidBrush lb = new SolidBrush(Mix(body, Color.Black, 0.18f))) {
                for (int i = 0; i < 4; i++) {
                    float lift = work ? (float)Math.Max(0, Math.Sin(t * 15 + ph + (i % 2) * Math.PI)) * 0.55f * u : 0f;
                    RectangleF lr = new RectangleF(cx + legX[i] * u, ground - legH - lift - bob * 0.3f, legW, legH);
                    using (GraphicsPath lp = Round(lr, legW * 0.45f)) g.FillPath(lb, lp);
                }
            }

            // Тельце.
            float bw = u * 9.4f, bh = u * 5.9f * sq;
            float by = ground - legH * 0.92f - bh - bob;
            RectangleF br = new RectangleF(cx - bw / 2f, by, bw, bh);

            // Ручки: левая и правая; зовёт или машет — правая поднята и качается.
            float wave = m != null ? m.Wave : 0f;
            if (calls) wave = Math.Max(wave, 0.55f + 0.45f * (float)Math.Sin(t * 6 + ph));
            float armW = u * 2.0f, armH = u * 1.9f, armY = br.Y + bh * 0.42f;
            Color armC = Mix(body, Color.Black, 0.06f);
            using (SolidBrush ab = new SolidBrush(armC)) {
                using (GraphicsPath ap = Round(new RectangleF(br.X - armW * 0.82f, armY, armW, armH), u * 0.75f)) g.FillPath(ab, ap);
                if (wave < 0.05f) RightArm(g, ab, br, armY, armW, armH, u, 0f);
            }

            using (GraphicsPath bp = Round(br, u * 1.7f)) {
                using (LinearGradientBrush grad = new LinearGradientBrush(new RectangleF(br.X, br.Y - 1, br.Width, br.Height + 2), Mix(body, Color.White, 0.16f), Mix(body, Color.Black, 0.08f), LinearGradientMode.Vertical))
                    g.FillPath(grad, bp);
                // Блик сверху.
                using (GraphicsPath hp = Round(new RectangleF(br.X + u * 1.2f, br.Y + u * 0.45f, br.Width * 0.42f, u * 0.75f), u * 0.37f))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(55, 255, 255, 255))) g.FillPath(hb, hp);
            }

            // Машет — правая ручка поверх тельца, поднята вверх.
            if (wave >= 0.05f) using (SolidBrush ab = new SolidBrush(armC)) RightArm(g, ab, br, armY, armW, armH, u, wave);

            // Глаза.
            float eyeY = br.Y + bh * 0.34f, eyeDx = u * 2.35f, ew = u * 1.15f, eh = u * 1.55f;
            float lx = 0f, ly = 0f;
            if (m != null && m.HasLook) { lx = Math.Max(-1f, Math.Min(1f, m.LookX)) * m.LookW; ly = -Math.Max(-1f, Math.Min(1f, m.LookY)) * m.LookW; }
            else if (work) { lx = (float)Math.Sin(t * 1.3 + ph) * 0.8f; ly = 0.35f; }   // читает строки
            float ox = lx * u * 0.45f, oy = ly * u * 0.3f;
            string eyes = m != null && m.EyesOverride != null ? m.EyesOverride : null;
            if (eyes == null) {
                if (sleep) eyes = "closed";
                else if (st == "waiting") eyes = "happy";
                else if (st == "permission") eyes = "wide";
                else if (st == "error") eyes = "sad";
            }
            // Моргает (не спит, не «^ ^»).
            bool blink = eyes == null || eyes == "wide";
            if (blink && ((t + ph * 1.7f) % 4.3f) < 0.13f) eyes = "closed";
            Color ink = Color.FromArgb(0x24, 0x1C, 0x19);
            using (SolidBrush eb = new SolidBrush(ink))
            using (Pen ep = new Pen(ink, Math.Max(1f, u * 0.42f))) {
                ep.StartCap = LineCap.Round; ep.EndCap = LineCap.Round; ep.LineJoin = LineJoin.Round;
                for (int s = -1; s <= 1; s += 2) {
                    float ex = cx + s * eyeDx + ox, ey = eyeY + oy;
                    switch (eyes) {
                        case "closed":
                            g.DrawLine(ep, ex - ew * 0.55f, ey + eh * 0.15f, ex + ew * 0.55f, ey + eh * 0.15f);
                            break;
                        case "happy": case "smile":
                            g.DrawLines(ep, new PointF[] { new PointF(ex - ew * 0.6f, ey + eh * 0.25f), new PointF(ex, ey - eh * 0.2f), new PointF(ex + ew * 0.6f, ey + eh * 0.25f) });
                            break;
                        case "squint":
                            g.DrawLines(ep, new PointF[] { new PointF(ex - ew * 0.55f * s, ey - eh * 0.2f), new PointF(ex + ew * 0.45f * s, ey + eh * 0.05f), new PointF(ex - ew * 0.55f * s, ey + eh * 0.3f) });
                            break;
                        case "spiral":
                            g.DrawEllipse(ep, ex - ew * 0.5f, ey - ew * 0.5f, ew, ew);
                            break;
                        default: {
                            float k = eyes == "wide" ? 1.18f : 1f;
                            RectangleF er = new RectangleF(ex - ew * k / 2f, ey - eh * k / 2f, ew * k, eh * k);
                            g.FillEllipse(eb, er);
                            using (SolidBrush gl = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                                g.FillEllipse(gl, er.X + er.Width * 0.5f, er.Y + er.Height * 0.14f, er.Width * 0.36f, er.Width * 0.36f);
                            if (eyes == "sad") {
                                // Грустные брови: наклон к центру.
                                using (Pen bpn = new Pen(ink, Math.Max(1f, u * 0.32f))) {
                                    bpn.StartCap = LineCap.Round; bpn.EndCap = LineCap.Round;
                                    g.DrawLine(bpn, ex - s * ew * 0.75f, er.Y - u * 0.75f, ex + s * ew * 0.45f, er.Y - u * 0.35f);
                                }
                            }
                            break;
                        }
                    }
                }
            }
            // Брови вверх — удивился или зовёт.
            float brow = m != null ? m.Brow : 0f;
            if (calls) brow = Math.Max(brow, 0.8f);
            if (brow > 0.05f && eyes != "sad" && eyes != "closed") {
                using (Pen bpn = new Pen(Color.FromArgb((int)(200 * Math.Min(1f, brow)), ink), Math.Max(1f, u * 0.3f))) {
                    bpn.StartCap = LineCap.Round; bpn.EndCap = LineCap.Round;
                    for (int s = -1; s <= 1; s += 2) {
                        float ex = cx + s * eyeDx + ox, top = eyeY - eh * 0.75f - u * 0.35f * brow;
                        g.DrawLine(bpn, ex - ew * 0.5f, top + s * u * 0.1f * 0, ex + ew * 0.5f, top - u * 0.05f);
                    }
                }
            }

            // Румянец.
            using (SolidBrush ck = new SolidBrush(Color.FromArgb(70, 255, 120, 140))) {
                float cy = eyeY + eh * 0.75f;
                g.FillEllipse(ck, cx - eyeDx - u * 1.85f + ox * 0.5f, cy, u * 1.4f, u * 0.75f);
                g.FillEllipse(ck, cx + eyeDx + u * 0.45f + ox * 0.5f, cy, u * 1.4f, u * 0.75f);
            }

            // Ротик.
            string mouth = m != null && m.MouthOverride != null ? m.MouthOverride : null;
            float my = eyeY + eh * 0.95f, mx = cx + ox * 0.6f;
            using (Pen mp = new Pen(ink, Math.Max(1f, u * 0.3f))) {
                mp.StartCap = LineCap.Round; mp.EndCap = LineCap.Round; mp.LineJoin = LineJoin.Round;
                if (mouth == "flat" || (mouth == null && work)) g.DrawLine(mp, mx - u * 0.45f, my + u * 0.15f, mx + u * 0.45f, my + u * 0.15f);
                else if (mouth == "wavy") g.DrawBezier(mp, mx - u * 0.7f, my, mx - u * 0.25f, my - u * 0.4f, mx + u * 0.25f, my + u * 0.4f, mx + u * 0.7f, my);
                else if (st == "error") g.DrawArc(mp, mx - u * 0.55f, my + u * 0.05f, u * 1.1f, u * 0.8f, 200, 140);
                else if (eyes == "wide" || calls) {
                    using (SolidBrush mb = new SolidBrush(ink)) g.FillEllipse(mb, mx - u * 0.32f, my - u * 0.05f, u * 0.64f, u * 0.6f);
                } else if (!sleep) {
                    // «w» — маленькая довольная улыбка.
                    g.DrawLines(mp, new PointF[] { new PointF(mx - u * 0.6f, my), new PointF(mx - u * 0.3f, my + u * 0.35f), new PointF(mx, my), new PointF(mx + u * 0.3f, my + u * 0.35f), new PointF(mx + u * 0.6f, my) });
                }
            }

            // Над головой: «?» — вопрос к вам, «!» — разрешение или ошибка, «z» — спит.
            string mark = st == "ask" ? "?" : st == "permission" ? "!" : st == "error" ? "!" : sleep ? "z" : null;
            if (mark != null) {
                float pulse = sleep ? 0f : (float)Math.Max(0, Math.Sin(t * 3.2 + ph)) * 0.25f * u;
                float rr = u * 1.5f, bx = br.Right - u * 0.4f, byy = br.Y - u * 1.1f - pulse;
                if (sleep) {
                    float drift = (float)((t * 0.6 + ph) % 1.0);
                    bx += drift * u * 1.2f; byy -= drift * u * 1.6f;
                    using (Font zf = new Font("Segoe UI", Math.Max(5f, u * 1.9f), FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush zb = new SolidBrush(Color.FromArgb((int)(220 * (1 - drift)), 200, 200, 210)))
                        g.DrawString("z", zf, zb, bx - u * 0.5f, byy - u * 1.2f);
                } else {
                    Color bc = st == "error" ? Color.FromArgb(0xFF, 0x5F, 0x57) : st == "permission" ? Color.FromArgb(0xFF, 0x9F, 0x0A) : Color.White;
                    Color tc = st == "ask" ? Color.FromArgb(0x24, 0x1C, 0x19) : Color.White;
                    using (SolidBrush bb = new SolidBrush(bc)) g.FillEllipse(bb, bx - rr, byy - rr, rr * 2, rr * 2);
                    using (Font mf = new Font("Segoe UI", Math.Max(5f, rr * 1.45f), FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush tb = new SolidBrush(tc))
                    using (StringFormat sf = new StringFormat()) {
                        sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(mark, mf, tb, new RectangleF(bx - rr, byy - rr + u * 0.08f, rr * 2, rr * 2), sf);
                    }
                }
            }
        }
    }
}
