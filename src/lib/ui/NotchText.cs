// claude-notifier: кэш надписей шторки.
// GDI-текст (TextRenderer) в кадре-картинке дорог: на каждую надпись GDI+ отдаёт HDC и копирует через него весь
// кадр (~1100×620) туда и обратно — ~0,27 мс, а надписей на странице 30–50: половина времени кадра уходила на это.
// Здесь надпись рисуется один раз тем же TextRenderer в маленькую маску — белым по чёрному, — яркость маски
// становится прозрачностью, цвет — цветом надписи. Дальше в кадр копируется готовая картинка (DrawImage, ~0,01 мс):
// раскладка (переносы, многоточия, выравнивание) та же — та же функция в прямоугольнике того же размера.
// Сдвиг, обрезка, повороты и масштаб Graphics применяются к картинке сами (у GDI-текста — только сдвиг и обрезка).
// Кэш — по тексту, шрифту, цвету, размеру и флагам; при переполнении старые надписи выбрасываются.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClaudeNotifier.Ui {
    internal static class TextCache {
        sealed class Entry { public Bitmap Bmp; public long Used; public int Px; }
        static readonly Dictionary<string, Entry> map = new Dictionary<string, Entry>();
        static readonly object gate = new object();
        static long clock, pixels;
        const long MaxPixels = 6000000;      // ~24 МБ масок
        const int MaxSprite = 700000;         // крупнее (длинный ответ целиком) — рисуем напрямую
        public static int Hits, Misses;       // для замеров

        public static bool Draw(Graphics g, string t, Font f, Rectangle r, Color c, TextFormatFlags fl) { return Draw(g, t, f, r, c, fl, 1f); }

        public static bool Draw(Graphics g, string t, Font f, Rectangle r, Color c, TextFormatFlags fl, float alpha) {
            if ((fl & TextFormatFlags.NoClipping) != 0) return false;      // текст за пределами прямоугольника
            if ((long)r.Width * r.Height > MaxSprite) return false;
            Bitmap bmp = Sprite(t, f, r.Width, r.Height, Color.FromArgb(255, c), fl);
            if (bmp == null) return false;
            float[] e;
            using (Matrix m = g.Transform) e = m.Elements;
            bool plain = e[0] == 1f && e[1] == 0f && e[2] == 0f && e[3] == 1f && e[4] == (float)Math.Round(e[4]) && e[5] == (float)Math.Round(e[5]);
            InterpolationMode im = g.InterpolationMode; PixelOffsetMode pm = g.PixelOffsetMode;
            // Без поворота и дробного сдвига — пиксель в пиксель; иначе — сглаженно.
            g.InterpolationMode = plain ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = plain ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;
            if (alpha >= 0.999f) g.DrawImage(bmp, r, 0, 0, r.Width, r.Height, GraphicsUnit.Pixel);
            else using (ImageAttributes ia = new ImageAttributes()) {
                ColorMatrix cm = new ColorMatrix(); cm.Matrix33 = Math.Max(0f, alpha);
                ia.SetColorMatrix(cm);
                g.DrawImage(bmp, r, 0, 0, r.Width, r.Height, GraphicsUnit.Pixel, ia);
            }
            g.InterpolationMode = im; g.PixelOffsetMode = pm;
            return true;
        }

        static Bitmap Sprite(string t, Font f, int w, int h, Color c, TextFormatFlags fl) {
            string key = string.Concat(t, "\u0001", f.Name, "|", f.Size.ToString("R"), "|", ((int)f.Unit).ToString(), "|", ((int)f.Style).ToString(),
                "\u0001", c.ToArgb().ToString(), "\u0001", w.ToString(), "x", h.ToString(), "\u0001", ((int)fl).ToString());
            lock (gate) {
                Entry en;
                if (map.TryGetValue(key, out en)) { en.Used = ++clock; Hits++; return en.Bmp; }
                Misses++;
                Bitmap b = Render(t, f, w, h, c, fl);
                if (b == null) return null;
                map[key] = new Entry { Bmp = b, Used = ++clock, Px = w * h };
                pixels += w * h;
                if (pixels > MaxPixels) Trim();
                return b;
            }
        }

        // Маска: белый текст на чёрном → прозрачность; цвет — заданный (готовая предумноженная картинка).
        static Bitmap Render(string t, Font f, int w, int h, Color c, TextFormatFlags fl) {
            Bitmap mask = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            try {
                using (Graphics mg = Graphics.FromImage(mask)) {
                    mg.Clear(Color.Black);
                    System.Windows.Forms.TextRenderer.DrawText(mg, t, f, new Rectangle(0, 0, w, h), Color.White,
                        fl & ~(TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform));
                }
                int n = w * h;
                int[] px = new int[n];
                BitmapData md = mask.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try {
                    if (md.Stride == w * 4) Marshal.Copy(md.Scan0, px, 0, n);
                    else for (int y = 0; y < h; y++) Marshal.Copy(new IntPtr(md.Scan0.ToInt64() + (long)y * md.Stride), px, y * w, w);
                } finally { mask.UnlockBits(md); }
                int cr = c.R, cg = c.G, cb = c.B;
                for (int i = 0; i < n; i++) {
                    int v = px[i];
                    int a = (((v >> 16) & 255) + ((v >> 8) & 255) + (v & 255) + 1) / 3;   // ClearType-каналы → общая плотность
                    px[i] = a == 0 ? 0 : (a << 24) | ((cr * a / 255) << 16) | ((cg * a / 255) << 8) | (cb * a / 255);
                }
                Bitmap outB = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                BitmapData od = outB.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try {
                    if (od.Stride == w * 4) Marshal.Copy(px, 0, od.Scan0, n);
                    else for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, new IntPtr(od.Scan0.ToInt64() + (long)y * od.Stride), w);
                } finally { outB.UnlockBits(od); }
                return outB;
            } catch { return null; }
            finally { mask.Dispose(); }
        }

        // Переполнение: выбросить давно не нужные надписи, пока не останется половина.
        static void Trim() {
            List<KeyValuePair<string, Entry>> all = new List<KeyValuePair<string, Entry>>(map);
            all.Sort(delegate (KeyValuePair<string, Entry> x, KeyValuePair<string, Entry> y) { return x.Value.Used.CompareTo(y.Value.Used); });
            foreach (KeyValuePair<string, Entry> kv in all) {
                if (pixels <= MaxPixels / 2) break;
                map.Remove(kv.Key); pixels -= kv.Value.Px; kv.Value.Bmp.Dispose();
            }
        }

        public static void Clear() {
            lock (gate) { foreach (Entry e in map.Values) e.Bmp.Dispose(); map.Clear(); pixels = 0; }
        }
    }
}
