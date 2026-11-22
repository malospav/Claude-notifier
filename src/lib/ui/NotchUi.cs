// claude-notifier: отклик интерфейса шторки — всё плавно и сразу.
//  • Наведение — подсветка нарастает за ~0,1 с, а не щёлкает; нажатие — кнопка и строка чуть «проседают».
//  • Тумблер — ползунок едет, цвет перетекает; полоски лимитов — подъезжают к новому значению.
//  • Прокрутка колёсиком — плавная; смена страницы и раздела настроек — содержимое въезжает и проявляется,
//    подсветка выбранного раздела переезжает к новому.
//  • Ответ кнопкой («Разрешить», «Продолжай») — на кнопке сразу «✓», пока трей отправляет.
// Значения — по реальному времени (экспонента), «меньше движения» в Windows — без анимации.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ClaudeNotifier.Ui {
    // Невидимый элемент в потоке трея: Wake() из любого потока — событие Woke в потоке трея (один раз, пока не
    // обработано). Шторка будит им трей, и команда щелчка выполняется сразу.
    public sealed class TrayWaker : Control {
        public event EventHandler Woke;
        int pending;
        public int Wakes;
        public void Wake() {
            if (!IsHandleCreated || IsDisposed) return;
            if (System.Threading.Interlocked.Exchange(ref pending, 1) == 1) return;
            try {
                BeginInvoke((MethodInvoker)delegate {
                    System.Threading.Interlocked.Exchange(ref pending, 0);
                    Wakes++;
                    EventHandler h = Woke; if (h != null) h(this, EventArgs.Empty);
                });
            } catch { System.Threading.Interlocked.Exchange(ref pending, 0); }
        }
    }

    public sealed partial class NotchView {
        // Тема шторки: тёмная (как вырез экрана) или светлая. В светлой серые тона шторки зеркалятся по яркости
        // (фон светлый, текст тёмный), цветные — акценты, статусы — остаются. Размер шторки — множитель к DPI.
        public static bool Light;
        public static float UserScale = 1f;

        internal static Color Pal(int hex) {
            Color c = Theme.Hex(hex);
            if (!Light) return c;
            int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
            if (max - min > 30) return c;   // цветной акцент
            float l = (max + min) / 510f, nl = 1f - l * 0.9f;
            int v = Math.Max(0, Math.Min(255, (int)(nl * 255)));
            return Color.FromArgb(c.A, v, v, Math.Min(255, v + 3));
        }
        static Color Fg { get { return Light ? Color.FromArgb(28, 28, 30) : Color.White; } }
        static Color Bg { get { return Light ? Color.FromArgb(242, 242, 246) : Color.Black; } }

        sealed class AnimValue { public float Cur, Target, Rate; public DateTime Seen; }
        readonly Dictionary<string, AnimValue> anims = new Dictionary<string, AnimValue>();
        readonly Dictionary<string, float> scrollShown = new Dictionary<string, float>();
        readonly Dictionary<string, DateTime> sentAt = new Dictionary<string, DateTime>();
        DateTime uiClock = DateTime.UtcNow;
        string pressed;
        bool uiBusy;

        public bool UiBusy { get { return uiBusy; } }
        // Для тестов: ход перехода страницы (0 → 1) и положение ползунка тумблера.
        public float PageProgress { get { AnimValue a; return anims.TryGetValue("page", out a) ? a.Cur : 1f; } }
        // Для тестов: места щелчков (в координатах окна) с их id.
        public KeyValuePair<Rectangle, string>[] HitList() { return hits.ToArray(); }
        public float SwitchPos(string key) { AnimValue a; return anims.TryGetValue("sw:" + key, out a) ? a.Cur : -1f; }

        // Плавное значение: тянется к цели со скоростью rate (1/с). Первый раз — сразу цель.
        float Anim(string key, float target, float rate) {
            AnimValue a;
            if (!anims.TryGetValue(key, out a)) { a = new AnimValue(); a.Cur = target; anims[key] = a; }
            a.Target = target; a.Rate = rate; a.Seen = DateTime.UtcNow;
            if (!Animate) a.Cur = target;
            else if (Math.Abs(a.Cur - target) > 0.002f) WakeUi();
            return a.Cur;
        }

        // Начать значение заново с from (переход страницы, раздела).
        void AnimFrom(string key, float from) {
            AnimValue a;
            if (!anims.TryGetValue(key, out a)) { a = new AnimValue(); a.Target = 1f; anims[key] = a; }
            a.Cur = Animate ? from : a.Target;
            a.Seen = DateTime.UtcNow;
            WakeUi();
        }

        float Hot(string id) { return id == null ? 0f : Anim("h:" + id, hover == id ? 1f : 0f, 22f); }
        float Press(string id) { return id == null ? 0f : Anim("p:" + id, pressed != null && pressed == id && hover == id ? 1f : 0f, pressed == id ? 45f : 14f); }

        // Отрисовка просит следующий кадр (сценка обновления, каскад строк, пружины, волны): без этого таймер
        // перерисовывал бы шторку только при движении значений Anim — и сценка шла бы рывками.
        bool uiWantFrame;

        void WakeUi() {
            uiBusy = true;
            uiWantFrame = true;
            if (!anim.Enabled && Visible) anim.Start();
            if (anim.Interval > 16) anim.Interval = 16;
        }

        // Кадр: значения подтягиваются к целям. true — что-то ещё движется.
        bool UiTick() {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Max(0, Math.Min(0.1, (now - uiClock).TotalSeconds));
            uiClock = now;
            bool busy = uiWantFrame;   // прошлый кадр попросил следующий
            uiWantFrame = false;
            List<string> stale = null;
            foreach (KeyValuePair<string, AnimValue> kv in anims) {
                AnimValue a = kv.Value;
                if ((now - a.Seen).TotalSeconds > 2) { if (stale == null) stale = new List<string>(); stale.Add(kv.Key); continue; }
                float d = a.Target - a.Cur;
                if (Math.Abs(d) < 0.002f) { a.Cur = a.Target; continue; }
                a.Cur += d * (1f - (float)Math.Exp(-dt * a.Rate));
                busy = true;
            }
            if (stale != null) foreach (string k in stale) anims.Remove(k);
            // Прокрутка.
            foreach (string page in new List<string>(scrollShown.Keys)) {
                int target; scrolls.TryGetValue(page, out target);
                float cur = scrollShown[page], d = target - cur;
                if (Math.Abs(d) < 0.5f) { scrollShown[page] = target; continue; }
                scrollShown[page] = cur + d * (1f - (float)Math.Exp(-dt * 16));
                busy = true;
            }
            uiBusy = busy;
            return busy;
        }

        // Показанная прокрутка страницы (плавно догоняет цель из scrolls).
        int ShownScroll(int target) {
            float s;
            if (!scrollShown.TryGetValue(Page, out s) || !Animate) { scrollShown[Page] = target; return target; }
            if (Math.Abs(s - target) > 0.5f) WakeUi();
            return (int)Math.Round(s);
        }

        void ResetScroll(string page) { scrolls[page] = 0; scrollShown[page] = 0; }

        // Переход страницы: 0 → 1 за ~0,2 с (содержимое въезжает справа на 16 px и проявляется из чёрного).
        float PageK() { return Anim("page", 1f, 13f); }
        float SectionK() { return Anim("section", 1f, 15f); }

        // Кроссфейд страниц и разделов: снимок того, что было на экране, тает поверх нового (~0,22 с). Без чёрного
        // провала и без сдвига — ничего не мигает и не едет.
        Bitmap pageShot;

        bool shotLive;   // снимок тает; буфер снимка переиспользуется (новая картинка на каждый переход — рывок кадра)

        void SnapPage() {
            shotLive = false;
            if (!Animate || !Expanded || !painted || lay.Width <= 0 || lay.Height <= 0) return;
            List<KeyValuePair<Rectangle, string>> keepHits = new List<KeyValuePair<Rectangle, string>>(hits);
            List<KeyValuePair<Rectangle, string>> keepTips = new List<KeyValuePair<Rectangle, string>>(tips);
            List<RectangleF> keepFaces = new List<RectangleF>(faceRects);
            Bitmap b = pageShot != null && pageShot.Width == lay.Width && pageShot.Height == lay.Height ? pageShot : null;
            if (b == null) {
                if (pageShot != null) { pageShot.Dispose(); pageShot = null; }
                b = new Bitmap(lay.Width, lay.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            }
            try {
                using (Graphics g2 = Graphics.FromImage(b)) {
                    g2.Clear(Bg);
                    g2.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    PaintExpanded(g2);
                }
                pageShot = b; shotLive = true;
                AnimFrom("page", 0f);
            } catch { if (b != pageShot) b.Dispose(); }
            finally {
                hits.Clear(); hits.AddRange(keepHits);
                tips.Clear(); tips.AddRange(keepTips);
                faceRects.Clear(); faceRects.AddRange(keepFaces);
            }
        }

        void PaintPageShot(Graphics g) {
            if (pageShot == null || !shotLive) return;
            float k = PageK();
            if (k >= 0.995f || !Animate) { shotLive = false; return; }
            float a = 1f - MascotMotion.Smooth(k);
            using (System.Drawing.Imaging.ImageAttributes ia = new System.Drawing.Imaging.ImageAttributes()) {
                System.Drawing.Imaging.ColorMatrix cm = new System.Drawing.Imaging.ColorMatrix(); cm.Matrix33 = a;
                ia.SetColorMatrix(cm);
                // Верхняя полоса (вкладки, лимиты, звук) одинакова на всех страницах — её не смешиваем.
                int top = theme.S(10) + theme.S(34) + theme.S(6);
                // Карточка сеанса слева одинакова на всех страницах — тает только правая часть.
                int h = Math.Min(pageShot.Height, lay.Height) - top, x0 = Math.Max(0, Math.Min(pageShotX, pageShot.Width)), w = pageShot.Width - x0;
                if (h > 0 && w > 0) g.DrawImage(pageShot, new Rectangle(x0, top, w, h), x0, top, w, h, GraphicsUnit.Pixel, ia);
            }
        }

        // Кнопка ответа нажата — на ней «✓» на 1,5 с.
        void MarkSent(string actId) { sentAt[actId] = DateTime.UtcNow; WakeUi(); }
        public bool Sent(string actId) { DateTime t; return sentAt.TryGetValue(actId, out t) && (DateTime.UtcNow - t).TotalSeconds < 1.5; }

        // Капсула с плавным наведением, «проседанием» при нажатии и галочкой после ответа.
        void PaintPill(Graphics g, Rectangle br, string text, string style, string id) {
            float h = Hot(id), p = Press(id);
            bool sent = id != null && (id.StartsWith("act:") || id.StartsWith("qact:")) && Sent(id.Substring(id.IndexOf(':') + 1));
            Color baseC = style == "primary" ? ButtonBlue(false) : Pal(0x2C2C2E);   // синий под белый текст — контраст 5,6:1
            Color hotC = style == "primary" ? ButtonBlue(true) : Pal(0x3A3A3C);
            Color fill = Draw.Mix(baseC, hotC, h);
            if (p > 0.01f) fill = Draw.Mix(fill, Bg, 0.18f * p);
            if (sent) fill = Draw.Mix(fill, Pal(0x30D158), 0.55f);
            float inset = p * Math.Max(1f, br.Height * 0.05f);
            RectangleF r = new RectangleF(br.X + inset, br.Y + inset, br.Width - inset * 2, br.Height - inset * 2);
            PillSurface(g, r, fill, style == "primary" || sent);   // материал: основная — градиент и блик (NotchMaterial.cs)
            PaintRipple(g, id, r, r.Height / 2f);   // волна от нажатия (NotchJuice.cs)
            Color tc = style == "destructive" && !sent ? DangerText : style == "primary" ? Color.White : Fg;   // на синем — белый и в светлой теме
            // С галочкой не помещается — одна галочка.
            string label = text;
            if (sent) label = TextRenderer.MeasureText("✓ " + text, fBold).Width <= br.Width - theme.S(8) ? "✓ " + text : "✓";
            TextRenderer.DrawText(g, label, fBold, br, tc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        // Тумблер: ползунок едет, цвет перетекает; при нажатии ползунок чуть вытягивается (как в iOS).
        void PaintSwitch(Graphics g, Rectangle t, string key, bool on, string hitId) {
            float k = Anim("sw:" + key, on ? 1f : 0f, 16f), p = Press(hitId);
            PaintSwitchFlash(g, t, key, on);   // включили — зелёное кольцо расходится
            Draw.Fill(g, t, t.Height / 2f, Draw.Mix(Pal(0x39393D), Pal(0x30D158), k));
            float kd = t.Height - theme.S(4), stretch = kd * Math.Max(0.18f * p, 0.38f * SwitchTravel(k));   // «желе» в пути
            float x0 = t.X + theme.S(2), x1 = t.Right - theme.S(2) - kd - stretch;
            float kx = x0 + (x1 - x0) * k;
            Draw.Fill(g, new RectangleF(kx, t.Y + theme.S(2), kd + stretch, kd), kd / 2, Color.FromArgb(255, 255, 255));
        }
    }
}
