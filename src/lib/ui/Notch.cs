// claude-notifier: элементы интерфейса в стиле Apple (WinForms + GDI+, C# 5 для csc из .NET Framework).
// Сгруппированные списки, сегментный переключатель, тумблер, кнопки-капсулы, ячейки кода, точка статуса для трея.
// Движение — по принципам Apple / Emil Kowalski: отклик на нажатие сразу, ease-out, прерываемые анимации
// с текущего значения, частые действия (обновление списка, клавиатура) не анимируются, «меньше движения» в Windows уважается.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClaudeNotifier.Ui {
    public sealed class NotchItem {
        public string Id = "";
        public string Title = "";
        public string Meta = "";          // «Терминал» / «Приложение» / устройство
        public string State = "";         // working | waiting | permission | error
        public string StateText = "";
        public string Preview = "";
        public string RequestTitle = "";
        public string[] Actions = new string[0];   // "id|текст|primary|secondary|destructive"
        public int Tools;                // действий Claude в сеансе: прибавилось — у сфинкса «Ага!»
        public int Agents;               // работающих агентов — огоньки вокруг головы
        public string Device = "";       // id устройства ('' — этот ПК): свой маскот
        public string Group = "";        // подпись группы в списке «Другие» («Этот ПК», «MacBook Air»)
        public long WaitSince;           // ждёт вас (запрос, ошибка, вопрос в ответе) с этого момента, UTC ticks; 0 — не ждёт
        public string Ask = "";          // что спрашивают — для бегущей строки («Закоммитить и отправить?»)
        public string Hint = "";         // подсказка над главным маскотом: что делает сейчас (действие, сколько работает, контекст)
        public bool Pinned;              // закреплён — звёздочка, всегда первым
        public string Project = "";      // проект (папка) — «Разрешить все» для запросов одного проекта
        public string[] Feed = new string[0];   // лента сеанса: "you|claude|tool" + "|HH:mm|текст"
        public bool CanQueue;            // сеанс этого ПК занят — задание можно поставить в очередь (поле ответа)
        public int Queued;               // заданий в очереди
        public string Changes = "";      // изменения в файлах: «3 файла · +120 −14» (' — не менял)
        public string NoReply = "";      // ответить отсюда нельзя — почему и где отвечать
        public bool Offline;             // устройство сеанса давно не на связи — отдельная группа, не зовёт
        public object Tag;
    }

    // Строка страницы: header | switch | choice | button | info | device | chart | note.
    public sealed class NotchRow {
        public string Kind = "info";
        public string Key = "";
        public string Title = "";
        public string Subtitle = "";
        public string Value = "";          // текст справа (кнопка, выбор, число)
        public bool On;                    // switch
        public string Dot = "";            // цвет точки слева (статус): online | working | ... ; '' — без точки
        public string[] Actions = new string[0];   // device: "id|текст|style"
        public double[] Values = new double[0];    // chart
        public string[] Labels = new string[0];
        public string[] ValueLabels = new string[0];
        public int Highlight = -1;
    }

    public sealed class NotchEventArgs : EventArgs {
        public string Kind;      // expand | collapse | page | plus | term | open | sound | close | action | set | row
        public string Id;        // сеанс (или ключ строки)
        public string Action;    // кнопка ответа, страница, действие строки
        public Point Location;   // экранные координаты щелчка
        public NotchEventArgs(string kind, string id, string action, Point location) { Kind = kind; Id = id; Action = action; Location = location; }
    }

    public sealed partial class NotchView : Control {
        // Текст шторки рисуется со сдвигом и обрезкой Graphics (содержимое смещено внутри окна и обрезается
        // растущей фигурой). Обычный TextRenderer то и другое игнорирует — текст «отставал» от фонов.
        // Быстро: GDI-текст в большом кадре шторки стоит ~0,27 мс за надпись (GDI+ копирует весь кадр через HDC туда
        // и обратно), а надписей на странице — 30–50. Поэтому надпись рисуется один раз в маленькую маску (белым по
        // чёрному) и дальше копируется из кэша готовой картинкой (~0,01 мс); сдвиг, обрезка и повороты Graphics
        // к ней применяются сами.
        static class TextRenderer {
            const TextFormatFlags P = TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.PreserveGraphicsClipping;
            public static void DrawText(IDeviceContext g, string t, Font f, Rectangle r, Color c) { DrawText(g, t, f, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); }
            public static void DrawText(IDeviceContext g, string t, Font f, Rectangle r, Color c, TextFormatFlags fl) {
                if (string.IsNullOrEmpty(t) || r.Width <= 0 || r.Height <= 0) return;
                Graphics gr = g as Graphics;
                if (gr == null || !TextCache.Draw(gr, t, f, r, c, fl)) System.Windows.Forms.TextRenderer.DrawText(g, t, f, r, c, fl | P);
            }
            // С прозрачностью (подсказка проявляется, текст сменяется): GDI-текст этого не умеет — только через кэш.
            public static void DrawFaded(Graphics g, string t, Font f, Rectangle r, Color c, TextFormatFlags fl, float alpha) {
                if (string.IsNullOrEmpty(t) || r.Width <= 0 || r.Height <= 0 || alpha <= 0.01f) return;
                if (!TextCache.Draw(g, t, f, r, c, fl, alpha)) System.Windows.Forms.TextRenderer.DrawText(g, t, f, r, c, fl | P);
            }
            public static void DrawText(IDeviceContext g, string t, Font f, Rectangle r, Color c, Color back, TextFormatFlags fl) { System.Windows.Forms.TextRenderer.DrawText(g, t, f, r, c, back, fl | P); }
            public static void DrawText(IDeviceContext g, string t, Font f, Point pt, Color c) { System.Windows.Forms.TextRenderer.DrawText(g, t, f, pt, c, P); }
            public static void DrawText(IDeviceContext g, string t, Font f, Point pt, Color c, TextFormatFlags fl) { System.Windows.Forms.TextRenderer.DrawText(g, t, f, pt, c, fl | P); }
            public static Size MeasureText(string t, Font f) { return System.Windows.Forms.TextRenderer.MeasureText(t, f); }
            public static Size MeasureText(string t, Font f, Size s) { return System.Windows.Forms.TextRenderer.MeasureText(t, f, s); }
            public static Size MeasureText(string t, Font f, Size s, TextFormatFlags fl) { return System.Windows.Forms.TextRenderer.MeasureText(t, f, s, fl); }
            public static Size MeasureText(IDeviceContext g, string t, Font f) { return System.Windows.Forms.TextRenderer.MeasureText(g, t, f); }
            public static Size MeasureText(IDeviceContext g, string t, Font f, Size s) { return System.Windows.Forms.TextRenderer.MeasureText(g, t, f, s); }
            public static Size MeasureText(IDeviceContext g, string t, Font f, Size s, TextFormatFlags fl) { return System.Windows.Forms.TextRenderer.MeasureText(g, t, f, s, fl); }
        }

        readonly List<NotchItem> items = new List<NotchItem>();
        readonly Dictionary<string, NotchRow[]> pages = new Dictionary<string, NotchRow[]>();
        readonly Dictionary<string, int> scrolls = new Dictionary<string, int>();
        readonly List<KeyValuePair<Rectangle, string>> hits = new List<KeyValuePair<Rectangle, string>>();
        readonly Timer anim = new Timer();
        readonly DateTime born = DateTime.UtcNow;
        int busyInterval = 100;
        Theme theme = Theme.Create(true);
        Font fTitle, fBody, fSmall, fBold, fHeader, fIcon, fIconSmall, fCard;   // fCard — крупный заголовок карточки сеанса
        string hover;
        int contentHeight, viewHeight;
        public bool Expanded;
        public string Page = "home";           // home | chat | stats | devices | settings
        public string SelectedId = "";
        // Полоски вверху: сколько осталось от лимитов Claude (5 часов и неделя), %; < 0 — нет данных.
        public bool ShowStats;            // загрузка ПК (ЦП, ГП, память) посередине свёрнутой шторки
        Rectangle statsRect;              // где нарисованы показатели — перерисовать только их при новом замере
        int statsShown = -1;              // номер замера SysStats, который сейчас на экране
        public float Left5 = -1, LeftWeek = -1;
        public string Detail5 = "", DetailWeek = "";
        public bool LimitsStale;               // данные старые (сервер давно не отвечал) — полоски серые
        public bool SoundOff;
        public event EventHandler<NotchEventArgs> Command;
        public event EventHandler PageChanged;
        public event EventHandler<NotchEventArgs> Local;   // раскрыть / свернуть — обрабатывает окно шторки сразу
        readonly Dictionary<string, string> answers = new Dictionary<string, string>();   // id сеанса → полный последний ответ

        public void SetAnswer(string id, string text) { answers[id ?? ""] = text ?? ""; Invalidate(); }
        public string Answer(string id) { string a; return answers.TryGetValue(id ?? "", out a) ? a : null; }

        // Cursor.Position бросает Win32Exception, когда ввод на чужом рабочем столе (окно UAC, экран блокировки):
        // в таймере это убило бы поток шторки. Последняя известная позиция — безопасная замена.
        static Point lastSafeCursor;
        internal static Point SafeCursor() {
            try { lastSafeCursor = Cursor.Position; } catch { }
            return lastSafeCursor;
        }

        public NotchView() {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Bg;
            AccessibleName = "Шторка Claude Notifier";   // экранный диктор: что это и что в нём (описание — из SetItems)
            AccessibleRole = AccessibleRole.Grouping;
            anim.Interval = 33;
            anim.Tick += delegate { try { AnimTick(); } catch (Exception e) { NotchHost.Report(e); } };
            peekTimer.Tick += delegate { try { EndPeek(); } catch (Exception e) { peekTimer.Stop(); NotchHost.Report(e); } };
            ApplyTheme(Theme.Create(true));
        }

        // Шаг таймера анимации. Исключение здесь ловит обработчик Tick: один сбойный кадр не должен
        // останавливать поток шторки.
        void AnimTick() {
            {
                Point c = SafeCursor();
                if (c != lastCursor) { lastCursor = c; lastMove = DateTime.UtcNow; }
                // Частота кадров по тому, что сейчас видно: сфинкс следит за курсором — 40 кадров/с; кто-то работает —
                // 30 (раскрыта) или 20 (свёрнута); все ждут — 10. Экран заблокирован, компьютер засыпает или вас нет
                // за компьютером (2 мин без ввода, шторка свёрнута) — анимация стоит, таймер лишь раз в секунду
                // проверяет, не вернулись ли вы.
                bool away = Away;
                // Раскрыта — всегда 60 кадров/с: после перехода страницы частота не падает до 10–40, и маскот (дыхание,
                // взгляд, мячик) не «дёргается», перескакивая с плавного движения на рваное. Рисуются только места маскотов.
                int want = Paused || away ? 1000 : Expanded && Animate ? 16 : busyInterval;
                // Пока что-то движется (прошлый кадр — 16 мс), интервал не трогаем: каждая смена Interval перезапускает
                // таймер, и кадры шли бы неровно. Спокойный интервал — когда движение закончилось.
                if (!(movingLastTick && Animate && !Paused && !away) && anim.Interval != want) anim.Interval = want;
                SetAbsent(Paused || away);   // ушли — копим события; вернулись — сводка
                if (Paused || away) { wasAway = true; return; }
                if (wasAway) { wasAway = false; Invalidate(); return; }
                // Игра или видео на весь экран на этом мониторе — свёрнутая шторка не анимируется (кадр раз в секунду).
                if (!Expanded && FullscreenOver()) { if (anim.Interval != 1000) anim.Interval = 1000; fullscreenPaused = true; return; }
                if (fullscreenPaused) { fullscreenPaused = false; Invalidate(); return; }
                // Двигаются только персонажи: перерисовываем их места, а не всю шторку (текст, кнопки, списки).
                // Загрузка ПК: замер нужен, пока показатели видны (раньше всех выходов ниже — иначе при свечении
                // замер не запрашивался и вместо цифр висели «—»); новый замер — перерисовать только их.
                bool statsNew = false;
                if (ShowStats && !Expanded) {
                    SysStats.Want();
                    int v = System.Threading.Thread.VolatileRead(ref SysStats.Version);
                    if (v != statsShown) { statsShown = v; statsNew = true; }
                }
                if (!painted) { Invalidate(); return; }
                // Кнопки решения у маскота, пружины маскотов, переходы интерфейса — перерисовать целиком.
                bool playing = PlayTick(), moving = StepMotions(), ui = UiTick();
            movingLastTick = (playing || moving || ui) && Animate;
            if (playing || moving || ui) {
                if (anim.Interval != 16 && Animate) anim.Interval = 16;   // что-то движется — 60 кадров/с
                Invalidate(); return;
            }
                // Внимание: свечение и бегущая строка меняются каждый кадр — свёрнутую (она маленькая) целиком;
                // главный маскот вырос — свёрнутой нужна другая высота.
                if (!Expanded && Attention) {
                    bool grown = Grown;
                    if (grown != grownShown) { grownShown = grown; RaiseCollapsedResize(); }
                    if (GlowItem() != null || PeekActive) { Invalidate(); return; }
                }
                if (statsNew) Invalidate(statsRect.Width > 0 ? Rectangle.Inflate(statsRect, 2, 2) : ClientRectangle);
                foreach (RectangleF fr in faceRects) {
                    RectangleF big = RectangleF.Inflate(fr, fr.Width * 0.35f + 2, fr.Height * 0.25f + 2);
                    Invalidate(Rectangle.Intersect(ClientRectangle, Rectangle.Round(big)));
                }
            }
        }

        public Theme Theme { get { return theme; } }

        public void ApplyTheme(Theme t) {
            theme = t;
            // Шрифты свои (каждый Fonts.* — новый объект): прежние освобождаем, иначе каждая смена темы их копит.
            // Размер шторки (компактная / обычная / крупная) — и для шрифтов, а не только для отступов: иначе в компактной
            // текст не помещался бы в строки, а в крупной казался мелким.
            float k = Math.Max(0.7f, Math.Min(1.5f, UserScale));
            fTitle = Fonts.Replace(fTitle, Fonts.Semibold(12f * k)); fCard = Fonts.Replace(fCard, Fonts.Display(14f * k)); fBody = Fonts.Replace(fBody, Fonts.Text(10f * k)); fSmall = Fonts.Replace(fSmall, Fonts.Text(9f * k));
            fBold = Fonts.Replace(fBold, Fonts.Semibold(10f * k)); fHeader = Fonts.Replace(fHeader, Fonts.Semibold(9f * k));
            fIcon = Fonts.Replace(fIcon, IconButton.IconFont(11f * k)); fIconSmall = Fonts.Replace(fIconSmall, IconButton.IconFont(9f * k));
            Invalidate();
        }

        public int Count { get { return items.Count; } }
        public NotchItem this[int i] { get { return items[i]; } }
        public NotchRow[] Rows(string page) { NotchRow[] r; return pages.TryGetValue(page, out r) ? r : new NotchRow[0]; }

        public NotchItem Selected {
            get {
                foreach (NotchItem it in items) if (it.Id == SelectedId) return it;
                return items.Count > 0 ? items[0] : null;
            }
        }

        // Выбор сеанса явно (щелчок, уведомление, «выдох») — раскрытие его не меняет.
        DateTime pickedAt = DateTime.MinValue;

        // Раскрыли шторку — слева сеанс, которому вы нужнее всего (ждёт вас), если только что не выбрали другой.
        public void Picked() { pickedAt = DateTime.UtcNow; }

        // Цвет маскота сеанса: выдаётся при первом появлении — первый свободный среди открытых сеансов (у соседей
        // разные цвета) и дальше не меняется. Число: индекс палитры + 8 × ритм.
        static readonly Dictionary<string, int> colorSeeds = new Dictionary<string, int>();
        int ColorSeed(string id) {
            int s;
            if (colorSeeds.TryGetValue(id, out s)) return s;
            int n = ClaudeMascot.Palette.Length;
            int[] used = new int[n];
            foreach (NotchItem x in items) { int o; if (x.Id != id && colorSeeds.TryGetValue(x.Id, out o)) used[o % n]++; }
            int best = 0;
            for (int i = 1; i < n; i++) if (used[i] < used[best]) best = i;
            s = best + n * ((id.GetHashCode() & 0x7fff) % 11);
            colorSeeds[id] = s;
            return s;
        }

        // Раскрыли шторку — сразу тот, кто ждёт вас дольше всех (черновик ответа у каждого сеанса свой — ничего не теряется);
        // только что выбрали сеанс сами (щелчок по маскоту, по строке) — он.
        public void PickNeeded() {
            if ((DateTime.UtcNow - pickedAt).TotalSeconds < 3) return;
            List<NotchItem> need = NeedOrder();
            if (need.Count > 0) SelectedId = need[0].Id;
        }

        // Кто ждёт вас — дольше ждущие первыми (разрешение без времени — как только что). Порядок внутри равных — как в списке.
        List<NotchItem> NeedOrder() {
            List<NotchItem> need = new List<NotchItem>();
            foreach (NotchItem it in items) if (Bucket(it) == "need") need.Add(it);
            SortByWait(need);
            return need;
        }
        static void SortByWait(List<NotchItem> list) {
            long now = DateTime.UtcNow.Ticks;
            for (int i = 1; i < list.Count; i++) {   // вставками — устойчиво
                NotchItem cur = list[i]; long k = cur.WaitSince > 0 ? cur.WaitSince : now;
                int j = i - 1;
                while (j >= 0 && (list[j].WaitSince > 0 ? list[j].WaitSince : now) > k) { list[j + 1] = list[j]; j--; }
                list[j + 1] = cur;
            }
        }

        public void SetItems(IEnumerable<NotchItem> list) {
            items.Clear();
            if (list != null) items.AddRange(list);
            // Для экранного диктора: сеансы и их статусы одной строкой.
            List<string> said = new List<string>();
            foreach (NotchItem x in items) said.Add(x.Title + ": " + x.StateText);
            AccessibleDescription = items.Count == 0 ? "Сеансов нет" : string.Join("; ", said.ToArray());
            if (Selected != null && Selected.Id != SelectedId) SelectedId = Selected.Id;
            TrackMoods();
            TrackMotions();
            TrackAttention();
            TryPendingQuick();
            UpdateTimer();
            Invalidate();
        }

        // --- Настроение сфинксов: «Ага!» на каждое новое действие Claude, задумчивость после долгой паузы ---
        sealed class MoodState { public int Tools = -1; public DateTime LastChange = DateTime.UtcNow; public readonly List<DateTime> Ahas = new List<DateTime>(); }
        sealed class LookState { public float X, Y, W; public DateTime At = DateTime.UtcNow; }
        readonly Dictionary<string, LookState> looks = new Dictionary<string, LookState>();
        readonly Dictionary<string, MoodState> moods = new Dictionary<string, MoodState>();
        Point lastCursor;
        DateTime lastMove = DateTime.MinValue;
        public static double DeepAfterSeconds = 25;   // столько секунд без действий — «задумался» (тесты уменьшают)

        void TrackMoods() {
            DateTime now = DateTime.UtcNow;
            HashSet<string> alive = new HashSet<string>();
            foreach (NotchItem it in items) {
                alive.Add(it.Id);
                MoodState m;
                if (!moods.TryGetValue(it.Id, out m)) { m = new MoodState(); m.Tools = it.Tools; moods[it.Id] = m; continue; }
                if (it.Tools > m.Tools && m.Tools >= 0) {
                    // Новые действия — до трёх «озарений» подряд, с паузой 0,9 с.
                    int n = Math.Min(3, it.Tools - m.Tools);
                    DateTime at = now;
                    if (m.Ahas.Count > 0 && m.Ahas[m.Ahas.Count - 1].AddMilliseconds(900) > at) at = m.Ahas[m.Ahas.Count - 1].AddMilliseconds(900);
                    for (int i = 0; i < n; i++) { m.Ahas.Add(at); at = at.AddMilliseconds(900); }
                    m.LastChange = now;
                }
                if (it.State != "working") m.LastChange = now;
                m.Tools = it.Tools;
            }
            foreach (string k in new List<string>(moods.Keys)) if (!alive.Contains(k)) moods.Remove(k);
        }

        public void PulseAha(string id) { MoodState m; if (moods.TryGetValue(id, out m)) { m.Ahas.Add(DateTime.UtcNow); m.LastChange = DateTime.UtcNow; } }

        public CatMood MoodFor(NotchItem it, RectangleF face, bool look) {
            CatMood md = new CatMood();
            md.Agents = it.Agents;
            DateTime now = DateTime.UtcNow;
            MoodState m;
            if (moods.TryGetValue(it.Id, out m)) {
                m.Ahas.RemoveAll(delegate (DateTime a) { return (now - a).TotalSeconds > 2; });
                DateTime latest = DateTime.MinValue;
                foreach (DateTime a in m.Ahas) if (a <= now && a > latest) latest = a;
                if (latest != DateTime.MinValue && (now - latest).TotalSeconds < 0.8) md.AhaAge = (float)(now - latest).TotalSeconds;   // «Ага!» длится 0,8 с
                md.Deep = it.State == "working" && md.AhaAge < 0 && (now - m.LastChange).TotalSeconds > DeepAfterSeconds;
            }
            // Курсор недавно двигался рядом — сфинкс смотрит на него (только крупные в раскрытой шторке).
            // Без рывков: взгляд догоняет курсор с затуханием (~0,15 с), а «вес» взгляда плавно растёт и спадает.
            if (look || !Expanded) {
                bool has = false; float tx = 0, ty = 0;
                if ((now - lastMove).TotalSeconds < 2.0 && IsHandleCreated && Animate) {
                    Point c = PointToScreen(new Point((int)(face.X + face.Width / 2) + origin.X, (int)(face.Y + face.Height / 2) + origin.Y));
                    Point cur = SafeCursor();
                    float dx = cur.X - c.X, dy = cur.Y - c.Y;
                    float nx = Expanded ? theme.S(700) : theme.S(320), ny = Expanded ? theme.S(500) : theme.S(200);
                    if (Math.Abs(dx) < nx && Math.Abs(dy) < ny) {
                        has = true;
                        tx = Math.Max(-1f, Math.Min(1f, dx / theme.S(240)));
                        ty = Math.Max(-1f, Math.Min(1f, -dy / theme.S(200)));
                    }
                }
                LookState ls;
                if (!looks.TryGetValue(it.Id, out ls)) { ls = new LookState(); looks[it.Id] = ls; if (has) { ls.X = tx; ls.Y = ty; } }
                float dt = (float)Math.Max(0, Math.Min(0.1, (now - ls.At).TotalSeconds));
                ls.At = now;
                float follow = 1f - (float)Math.Exp(-dt * 7.0), fade = 1f - (float)Math.Exp(-dt * 4.0);
                if (has) { ls.X += (tx - ls.X) * follow; ls.Y += (ty - ls.Y) * follow; }
                ls.W += ((has ? 1f : 0f) - ls.W) * fade;
                if (ls.W > 0.01f) {
                    md.HasLook = true; md.LookX = ls.X; md.LookY = ls.Y; md.LookW = ls.W;
                    if (!Expanded && !Morphing) md.Lean += 4f * ls.X * ls.W;   // свёрнутая: курсор рядом — чуть наклоняется к нему
                }
            }
            return md;
        }

        readonly List<RectangleF> faceRects = new List<RectangleF>();
        bool painted, wasAway, movingLastTick;
        public static int AwaySeconds = 120;
        // Вас нет за компьютером: давно не было ввода, а шторка свёрнута (раскрытую не замораживаем).
        public bool Away { get { return !Expanded && AwaySeconds > 0 && Native.InputIdleSeconds() >= AwaySeconds; } }
        // Пауза анимации (экран заблокирован, компьютер засыпает) — ставит NotchHost.
        public static volatile bool Paused;
        void PaintFace(Graphics g, RectangleF r, NotchItem it, bool look) { PaintFace(g, r, it, look, false); }
        void PaintFace(Graphics g, RectangleF r, NotchItem it, bool look, bool main) {
            RectangleF fr = r; fr.Offset(origin.X, origin.Y);
            faceRects.Add(fr);
            if (it == null) {
                if (main) { CatMood m0 = new CatMood(); MotionMood(MotionFor(null), null, m0, r, 0); PaintPlayFace(g, r, null, m0, 0); }
                else Mascot.Paint(g, r, "none", T, 0, Animate, null);
                return;
            }
            int seed = ColorSeed(it.Id);   // свой цвет у сеанса (ClaudeMascot.Palette) и свой ритм
            CatMood md = MoodFor(it, r, look);
            md.Asks = Bucket(it) == "need";
            // Маскот зовёт: раз в CallEverySeconds сеанс, который ждёт вас, подпрыгивает и «стучит» по шторке
            // (дрожь в стороны), с выражением «Ага!». Только в свёрнутой и только если анимации включены.
            if (!Expanded && Attention && Animate && NeedsYou(it)) {
                double age = WaitAge(it), ph = (age + seed * 0.37) % CallEverySeconds;
                if (age > 3 && ph < 1.4) {
                    float k = (float)(ph / 1.4);
                    float shake = (float)Math.Sin(ph * Math.PI * 12) * theme.S(2.5f) * (1 - k);
                    float hop = (float)Math.Abs(Math.Sin(ph * Math.PI * 2.2)) * r.Height * 0.10f;
                    r.Offset(shake, -hop);
                    md.AhaAge = (float)(ph % 0.8);
                }
            }
            FaceMotion fm = MotionFor(it);
            MotionMood(fm, it, md, r, seed);
            if (main) { PaintPlayFace(g, r, it, md, seed); return; }
            DrawMascot(g, r, it, it.State, seed, md, fm);
        }

        public void SetRows(string page, NotchRow[] rows) { pages[page] = rows ?? new NotchRow[0]; Invalidate(); }

        public void SetPage(string page) {
            if (Page == page) return;
            SnapPage();   // снимок старой страницы — он растает поверх новой
            SetTip(null, Rectangle.Empty);   // подсказка старой страницы не висит над новой
            Page = page;
            MarkPageShown(false);   // строки новой страницы въезжают каскадом
            EventHandler h = PageChanged; if (h != null) h(this, EventArgs.Empty);
            Invalidate();
        }

        // Анимация персонажей: 30 кадров/с, пока кто-то работает или ждёт решения; иначе — только моргание.
        internal void UpdateTimer() {
            bool busy = false;
            foreach (NotchItem it in items) if (it.State == "working" || it.State == "permission" || it.State == "stalled") busy = true;
            // Загрузка ПК обновляется и без сеансов, и при выключенных эффектах анимации — таймер нужен и тогда.
            bool need = Visible && ((Motion.Enabled && items.Count > 0) || (ShowStats && !Expanded));
            busyInterval = busy ? (Expanded ? 33 : 50) : 100;   // свёрнутая — 20 кадров/с хватает
            int interval = Expanded && Motion.Enabled ? 16 : busyInterval;   // раскрыта — ровные 60 кадров/с (см. AnimTick)
            if (anim.Interval != interval) anim.Interval = interval;
            if (need && !anim.Enabled) anim.Start();
            if (!need && anim.Enabled) anim.Stop();
        }

        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); UpdateTimer(); }
        protected override void Dispose(bool disposing) {
            if (disposing) { anim.Dispose(); peekTimer.Dispose(); if (pageShot != null) { pageShot.Dispose(); pageShot = null; } Fonts.Free(fTitle, fBody, fSmall, fBold, fHeader, fIcon, fIconSmall, fCard); }
            base.Dispose(disposing);
        }

        float T { get { return (float)(DateTime.UtcNow - born).TotalSeconds; } }
        bool Animate { get { return Motion.Enabled; } }
        bool SessionPage { get { return Page == "home"; } }

        // Раскладка раскрытой шторки: слева — карточка сеанса (на всех страницах), справа — страница меню.
        public int SplitLeftWidth(int W) { return Math.Max(theme.S(300), Math.Min(theme.S(420), (int)(W * 0.39f))); }
        public int SplitRightWidth(int W) { return W - theme.S(14) * 3 - SplitLeftWidth(W); }
        int pageShotX;   // кроссфейд страниц — только правая часть: карточка слева не мигает

        NotchItem Main() {
            // Главный — кто ждёт вас: сначала запрос разрешения (Claude стоит), потом вопрос или ошибка; среди них — дольше ждущий.
            List<NotchItem> need = NeedOrder();
            foreach (NotchItem it in need) if (it.State == "permission") return it;
            if (need.Count > 0) return need[0];
            return Selected;
        }

        // --- Внимание к шторке: «выдох» с текстом, свечение по краю, маскот зовёт, растёт, бегущая строка
        // с вопросом, сводка, когда вы вернулись. Всё — только в свёрнутой шторке; выключается настройкой. ---
        public bool Attention = true;
        public event EventHandler CollapsedResize;   // свёрнутой нужен другой размер (выдох, рост, место под вопрос)
        public static double GrowAfterSeconds = 120, GlowFullSeconds = 300, CallEverySeconds = 24;   // тесты уменьшают
        readonly Timer peekTimer = new Timer();
        string peekText = "";
        NotchItem peekItem;
        int peekWidth;
        readonly Dictionary<string, long> prevWait = new Dictionary<string, long>();
        readonly Dictionary<string, string> prevState = new Dictionary<string, string>();
        readonly HashSet<string> awayChanged = new HashSet<string>();
        bool attentionPrimed, absent, grownShown, askShown;

        static bool NeedsYou(NotchItem it) { return it != null && it.WaitSince > 0; }
        static double WaitAge(NotchItem it) { return it == null || it.WaitSince <= 0 ? 0 : Math.Max(0, (DateTime.UtcNow.Ticks - it.WaitSince) / 1e7); }

        public bool PeekActive { get { return peekText.Length > 0; } }
        public string PeekText { get { return peekText; } }
        public int PeekWidth { get { return peekWidth; } }
        // Главный сеанс ждёт дольше GrowAfterSeconds — его маскот крупнее, шторка выше.
        public bool Grown { get { NotchItem m = Main(); return Attention && NeedsYou(m) && WaitAge(m) >= GrowAfterSeconds; } }
        float GrowK(NotchItem m) { return Attention && NeedsYou(m) ? (float)Math.Max(0, Math.Min(1, (WaitAge(m) - GrowAfterSeconds) / GrowAfterSeconds)) : 0f; }
        // Есть вопрос для бегущей строки — посередине свёрнутой нужно место.
        public bool HasAsk { get { if (!Attention) return false; foreach (NotchItem it in items) if (NeedsYou(it) && !string.IsNullOrEmpty(it.Ask)) return true; return false; } }
        NotchItem GlowItem() {
            NotchItem best = null; int rank = 0;
            foreach (NotchItem it in items) {
                if (!NeedsYou(it)) continue;
                int r = it.State == "error" ? 3 : it.State == "permission" ? 2 : 1;
                if (r > rank) { rank = r; best = it; }
            }
            return best;
        }

        void RaiseCollapsedResize() { EventHandler h = CollapsedResize; if (h != null) h(this, EventArgs.Empty); }

        static string Lower(string s) { return string.IsNullOrEmpty(s) ? s : char.ToLower(s[0]) + s.Substring(1); }
        static string Plural(int n, string one, string few, string many) {
            int m10 = n % 10, m100 = n % 100;
            if (m10 == 1 && m100 != 11) return one;
            if (m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14)) return few;
            return many;
        }

        string PeekLine(NotchItem it) {
            string what = it.State == "permission" ? "нужно разрешение" : it.State == "error" ? "ошибка" : "ждёт ответа";
            string who = string.IsNullOrEmpty(it.Device) ? it.Title : it.Meta + " · " + it.Title;
            return who + " — " + what;
        }

        // Новые «ждёт вас» → «выдох»; пока вас нет — запомнить для сводки. Первый вызов только запоминает.
        void TrackAttention() {
            NotchItem fresh = null;
            HashSet<string> alive = new HashSet<string>();
            foreach (NotchItem it in items) {
                alive.Add(it.Id);
                long pw; bool known = prevWait.TryGetValue(it.Id, out pw);
                string ps; prevState.TryGetValue(it.Id, out ps);
                bool isNew = NeedsYou(it) && (!known || pw != it.WaitSince);
                bool done = ps == "working" && it.State == "waiting";
                if (attentionPrimed && (isNew || done) && absent) awayChanged.Add(it.Id);
                if (attentionPrimed && isNew && !absent && fresh == null) fresh = it;
                prevWait[it.Id] = it.WaitSince; prevState[it.Id] = it.State;
            }
            foreach (string k in new List<string>(prevWait.Keys)) if (!alive.Contains(k)) { prevWait.Remove(k); prevState.Remove(k); }
            attentionPrimed = true;
            if (fresh != null && Attention && !Expanded) StartPeek(PeekLine(fresh), fresh, 2200);
            bool ask = HasAsk;
            if (ask != askShown) { askShown = ask; RaiseCollapsedResize(); }
        }

        public void StartPeek(string text, NotchItem item, int ms) {
            if (string.IsNullOrEmpty(text)) return;
            peekText = text; peekItem = item;
            if (item != null && !Expanded) { SelectedId = item.Id; pickedAt = DateTime.UtcNow; }   // щелчок по шторке — сразу этот сеанс
            int fw = (int)Math.Round(Math.Min(theme.S(38) * 0.8f, theme.S(30)) * 1.3f);
            peekWidth = theme.S(16) + fw + theme.S(14) + TextRenderer.MeasureText(text, fBold).Width + theme.S(22);
            if (peekTimer.Enabled) peekTimer.Stop();
            peekTimer.Interval = Math.Max(300, ms);
            peekTimer.Start();
            RaiseCollapsedResize();
            Invalidate();
        }

        void EndPeek() {
            peekTimer.Stop();
            if (!PeekActive) return;
            peekText = ""; peekItem = null;
            RaiseCollapsedResize();
            Invalidate();
        }

        // Вы вернулись — что произошло, пока вас не было: «2 готово, 1 ждёт разрешения».
        void ShowAwaySummary() {
            int done = 0, perm = 0, err = 0, ask = 0;
            NotchItem first = null;
            foreach (NotchItem it in items) {
                if (!awayChanged.Contains(it.Id)) continue;
                if (it.State == "permission") perm++;
                else if (it.State == "error") err++;
                else if (it.State == "waiting" && NeedsYou(it)) ask++;
                else if (it.State == "waiting") done++;
                else continue;
                if (first == null && NeedsYou(it)) first = it;
            }
            awayChanged.Clear();
            List<string> parts = new List<string>();
            if (done > 0) parts.Add(done + " готово");
            if (ask > 0) parts.Add(ask + " " + Plural(ask, "ждёт ответа", "ждут ответа", "ждут ответа"));
            if (perm > 0) parts.Add(perm + " " + Plural(perm, "ждёт разрешения", "ждут разрешения", "ждут разрешения"));
            if (err > 0) parts.Add(err + " " + Plural(err, "ошибка", "ошибки", "ошибок"));
            if (parts.Count == 0 || !Attention || Expanded) return;
            StartPeek("Пока вас не было: " + string.Join(", ", parts.ToArray()), first, 6000);
        }

        // Для тестов и трея: отметить уход / возвращение (обычно это делает таймер по простою и блокировке).
        public void SetAbsent(bool value) {
            if (value == absent) return;
            absent = value;
            if (value) awayChanged.Clear(); else ShowAwaySummary();
        }

        void Hit(Rectangle r, string id) { r.Offset(origin); hits.Add(new KeyValuePair<Rectangle, string>(r, id)); }
        // Кнопки-селекты (строки choice): где нарисованы — список вариантов открывается ровно под кнопкой.
        readonly Dictionary<string, Rectangle> selectAnchors = new Dictionary<string, Rectangle>();
        // Обрезанные многоточием подписи строк настроек: где и полный текст — подсказка при наведении.
        readonly List<KeyValuePair<Rectangle, string>> tips = new List<KeyValuePair<Rectangle, string>>();
        void Tip(Rectangle r, string text, Font f) {
            if (string.IsNullOrEmpty(text) || TextRenderer.MeasureText(text, f).Width <= r.Width) return;
            r.Offset(origin);
            tips.Add(new KeyValuePair<Rectangle, string>(r, text));
        }
        void UpdateTip(Point p) {
            string text = null; Rectangle at = Rectangle.Empty;
            foreach (KeyValuePair<Rectangle, string> t in tips) if (t.Key.Contains(p)) { text = t.Value; at = t.Key; break; }
            if (text == tipText) return;
            SetTip(text, at);   // своя подсказка в стиле шторки (NotchTip.cs)
        }

        // --- Раскрытие без рывков: окно на время анимации не меняет размер и форму (это дорого и дёргается),
        // а внутри прозрачного окна плавно растёт нарисованная фигура шторки. Содержимое не перекладывается:
        // раскрытая раскладка проявляется из чёрного, свёрнутая — гаснет (и наоборот при сворачивании).
        public static readonly Color Key = Color.FromArgb(255, 1, 0, 1);   // прозрачный цвет окна (щелчки проходят насквозь)
        public RectangleF Shape;          // фигура шторки в координатах окна; пусто — всё окно
        public float Corner = -1;         // радиус нижних углов; < 0 — по размеру
        public bool Morphing;             // идёт переход свёрнута ↔ раскрыта
        // Шторка меняет размер (пружина ещё не дошла до цели): полосу прокрутки не показываем — иначе она мелькает.
        bool Resizing { get { return Shape.Width > 0 && Expanded && LayoutExpanded.Height > 0 && Math.Abs(Shape.Height - LayoutExpanded.Height) > 1.5f; } }
        public float Progress;            // 0 — свёрнута, 1 — раскрыта (по высоте фигуры)
        public Size LayoutExpanded, LayoutCollapsed;
        Point origin;                     // где начинается раскладка содержимого
        Size lay;                         // размер раскладки содержимого

        public RectangleF ShapeRect { get { return Shape.Width > 0 && Shape.Height > 0 ? Shape : new RectangleF(0, 0, ClientSize.Width, ClientSize.Height); } }

        public static GraphicsPath ShapePath(RectangleF s, float r) {
            GraphicsPath p = new GraphicsPath();
            r = Math.Max(0.5f, Math.Min(r, Math.Min(s.Width, s.Height) / 2f));
            p.AddLine(s.Left, s.Top, s.Right, s.Top);
            p.AddLine(s.Right, s.Top, s.Right, s.Bottom - r);
            p.AddArc(s.Right - 2 * r, s.Bottom - 2 * r, 2 * r, 2 * r, 0, 90);
            p.AddLine(s.Right - r, s.Bottom, s.Left + r, s.Bottom);
            p.AddArc(s.Left, s.Bottom - 2 * r, 2 * r, 2 * r, 90, 90);
            p.CloseFigure();
            return p;
        }

        public double PaintMaxMs, PaintSumMs; public int PaintCount;   // замер отрисовки в переходе
        protected override void OnPaint(PaintEventArgs e) {
            System.Diagnostics.Stopwatch pw = System.Diagnostics.Stopwatch.StartNew();
            try { PaintNotch(e); }
            finally {
                if (Morphing) { double ms = pw.Elapsed.TotalMilliseconds; PaintSumMs += ms; PaintCount++; if (ms > PaintMaxMs) PaintMaxMs = ms; }
            }
        }

        // Шторка в layered-окне: рисуется не сама (WM_PAINT), а в буфер окна (PaintInto); вне фигуры — прозрачно.
        public bool External;
        public Color Outside = Key;
        public void PaintInto(Graphics g, Rectangle clip) { PaintNotch(new PaintEventArgs(g, clip)); }
        public float CornerRadius {
            get { RectangleF s = ShapeRect; return Corner >= 0 ? Corner : (Expanded ? Math.Min(s.Height * 0.12f + 6, 28) : s.Height * 0.45f); }
        }
        protected override void WndProc(ref Message m) {
            // В layered-окне дочерние окна на экран не выводятся: свой WM_PAINT только подтверждаем (без работы).
            if (External && m.Msg == 0x000F) { Native.ValidateAll(Handle); return; }
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!External) base.OnPaintBackground(e); }

        void PaintNotch(PaintEventArgs e) {
            Graphics g = e.Graphics;
            RectangleF s = ShapeRect;
            float r = CornerRadius;
            hits.Clear();
            tips.Clear();
            faceRects.Clear();
            // Что рисуем: в переходе до 40 % высоты — свёрнутую раскладку, дальше — раскрытую.
            bool showExpanded = Morphing ? Progress > 0.4f : Expanded;
            // Пока фигура в движении — раскладка итогового размера (содержимое не «плывёт»), в покое — по окну.
            Size want = showExpanded ? LayoutExpanded : LayoutCollapsed;
            // Раскладка. Раскрытие и сворачивание — по итоговому размеру (содержимое проявляется уже на своих местах).
            // Остальные изменения размера (другая страница, кнопки решения у маскота, «выдох») — раскладка
            // перестраивается вслед за фигурой: кнопки у края плавно едут вместе с ним и не уходят за шторку.
            // Ширина раскрытой шторки у всех страниц одна, так что там меняется только высота: переносы текста и
            // многоточия не пересчитываются — ничего не мерцает. Края округляются одинаково (левый и правый
            // отдельно) — иначе содержимое дрожало бы на пиксель туда-обратно, пока фигура движется.
            if (Shape.Width > 0 && want.Width > 0 && Morphing) {
                lay = want;
                origin = new Point((int)Math.Round(s.X + (s.Width - lay.Width) / 2f), (int)Math.Round(s.Y));
            } else {
                int l = (int)Math.Round(s.X), rt = (int)Math.Round(s.Right), tp = (int)Math.Round(s.Y), bt = (int)Math.Round(s.Bottom);
                lay = new Size(Math.Max(1, rt - l), Math.Max(1, bt - tp));
                origin = new Point(l, tp);
            }
            using (GraphicsPath path = ShapePath(s, r)) {
                // Углы шторки — рисованные (у окна нет Region); вне фигуры — прозрачное.
                g.Clear(Outside);
                g.SmoothingMode = SmoothingMode.None;   // край без сглаживания — иначе цветная кайма у прозрачного цвета
                using (SolidBrush b = new SolidBrush(Bg)) g.FillPath(b, path);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                GraphicsState st = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                if (Morphing && showExpanded && lastMainWin.Width > 0 && Animate) {
                    // Раскрытие «из маскота»: содержимое проявляется кругом от главного маскота (и сворачивается в него).
                    PointF c0 = new PointF(lastMainWin.X + lastMainWin.Width / 2f, lastMainWin.Y + lastMainWin.Height / 2f);
                    float far = 0;
                    foreach (PointF corner in new PointF[] { new PointF(s.Left, s.Top), new PointF(s.Right, s.Top), new PointF(s.Left, s.Bottom), new PointF(s.Right, s.Bottom) })
                        far = Math.Max(far, (float)Math.Sqrt((corner.X - c0.X) * (corner.X - c0.X) + (corner.Y - c0.Y) * (corner.Y - c0.Y)));
                    float k = MascotMotion.Smooth(Math.Max(0f, Math.Min(1f, (Progress - 0.3f) / 0.6f)));
                    float rad = Math.Max(1f, far * k);
                    using (GraphicsPath circle = new GraphicsPath()) {
                        circle.AddEllipse(c0.X - rad, c0.Y - rad, rad * 2, rad * 2);
                        g.SetClip(circle, CombineMode.Intersect);
                    }
                }
                g.TranslateTransform(origin.X, origin.Y);
                if (showExpanded) { PaintExpanded(g); PaintPageShot(g); PaintFocusRing(g); } else PaintCollapsed(g);
                g.Restore(st);
                if (showExpanded && !Morphing) PaintNotchRim(g, path, s);   // кант по краю раскрытой шторки
                if (showExpanded && !Morphing) PaintTips(g, s);             // подсказка — поверх всего, внутри шторки
                // Проявление: поверх содержимого — чёрный с прозрачностью (дёшево, без отрисовки в отдельный кадр).
                if (Morphing) {
                    float veil = showExpanded ? 1f - Math.Min(1f, (Progress - 0.4f) / 0.45f) : Math.Min(1f, Progress / 0.4f);
                    int a = (int)Math.Round(255 * Math.Max(0f, Math.Min(1f, veil)));
                    if (a > 0) {
                        g.SmoothingMode = SmoothingMode.None;
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(a, Bg))) g.FillPath(b, path);   // в светлой теме — светлая вуаль, не чёрная
                    }
                }
            }
            painted = true;
        }

        void PaintCollapsed(Graphics g) {
            Hit(new Rectangle(0, 0, lay.Width, lay.Height), "expand");
            int h = lay.Height, pad = theme.S(16);
            // «Выдох»: на пару секунд — маскот и строка «MacBook · проект — нужно разрешение» (или сводка), без остального.
            if (PeekActive) {
                NotchItem pm = peekItem ?? Main();
                float ph = Math.Min(h * 0.8f, theme.S(30)), pw = ph * 1.3f;
                PaintFace(g, new RectangleF(pad, (h - ph) / 2, pw, ph), pm, false);
                int tx = pad + (int)pw + theme.S(12);
                TextRenderer.DrawText(g, peekText, fBold, new Rectangle(tx, 0, Math.Max(0, lay.Width - tx - theme.S(14)), h), Fg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                PaintGlow(g, h);
                return;
            }
            NotchItem main = Main();
            // Маскот растёт, пока сеанс ждёт вас дольше GrowAfterSeconds: «выходит вперёд» (шторка при этом выше).
            float grow = GrowK(main);
            float fh = Math.Min(h * 0.86f, theme.S(30) * (1f + 0.35f * grow)), fw = fh * 1.3f;
            NoteCollapsedMain(new RectangleF(pad, (h - fh) / 2, fw, fh), main);
            PaintFace(g, new RectangleF(pad, (h - fh) / 2, fw, fh), main, false, true);
            float sh = Math.Min(h * 0.6f, theme.S(23)), sw = sh * 1.3f, gap = theme.S(2);
            // Посередине — загрузка ПК или бегущая строка с вопросом; маленькие персонажи справа на них не заходят (лишние — «+N»).
            float statsRight = 0;
            statsRect = Rectangle.Empty;
            NotchItem asker = TickerItem();
            Rectangle sr = PaintQuick(g, h, pad + (int)fw + theme.S(12));   // кнопки решения у маскота — вместо всего посередине
            if (sr.Width == 0) {
                if (asker != null) sr = PaintTicker(g, h, pad + (int)fw + theme.S(12), asker);
                else if (ShowStats) sr = PaintStats(g, h);
            }
            if (sr.Width > 0) {
                statsRight = sr.Right + theme.S(10);
                statsRect = new Rectangle(sr.X + origin.X, sr.Y + origin.Y, sr.Width, sr.Height);
            }
            bool middle = sr.Width > 0;
            if (main != null) Hit(new Rectangle(pad, 0, (int)fw, h), "pick:" + main.Id);
            // Маленькие маскоты справа: сначала те, кто ждёт вас (дольше ждущие — ближе к главному), потом остальные.
            // Щелчок по маскоту — шторка раскрывается сразу на этом сеансе: можно печатать ответ.
            List<NotchItem> small = new List<NotchItem>();
            foreach (NotchItem it in NeedOrder()) if (main == null || it.Id != main.Id) small.Add(it);
            foreach (NotchItem it in items) if ((main == null || it.Id != main.Id) && Bucket(it) != "need") small.Add(it);
            int waiting = 0;
            foreach (NotchItem it in items) if (Bucket(it) == "need") waiting++;
            // Сколько поместится: не больше 5 и не заходя на середину.
            float x = lay.Width - pad;
            int fit = 0;
            for (int i = 0; i < small.Count && fit < 5; i++) {
                if (middle && x - sw < statsRight + theme.S(22)) break;
                x -= sw + gap; fit++;
            }
            int rest = small.Count - fit;
            x = lay.Width - pad;
            for (int i = fit - 1; i >= 0; i--) {
                NotchItem it = small[i];
                x -= sw;
                RectangleF fr = new RectangleF(x, (h - sh) / 2, sw, sh);
                PaintFace(g, fr, it, false);
                Hit(Rectangle.Round(fr), "pick:" + it.Id);
                x -= gap;
            }
            PaintLeaving(g);   // закрытые сеансы машут и уходят вниз
            if (rest > 0) {
                string more = "+" + rest;
                int mw = TextRenderer.MeasureText(more, fSmall).Width;
                x -= mw;
                TextRenderer.DrawText(g, more, fSmall, new Rectangle((int)x, 0, mw, h), MutedC, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                x -= theme.S(6);
            }
            // «2 ждут» — сколько сеансов ждут вас, если их больше одного (один — видно по главному маскоту и свечению).
            if (waiting > 1 && asker == null) {   // с бегущей строкой счёт — в ней
                string cnt = waiting + " " + (waiting % 10 == 1 && waiting % 100 != 11 ? "ждёт" : "ждут");
                int cw = TextRenderer.MeasureText(cnt, fBold).Width;
                if (x - cw > Math.Max(statsRight, pad + fw + theme.S(10))) {
                    TextRenderer.DrawText(g, cnt, fBold, new Rectangle((int)x - cw, 0, cw, h), TrayDot.ColorFor("permission"), TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                }
            }
            PaintGlow(g, h);
        }

        // Бегущая строка: вместо загрузки ПК на 5 с из каждых 15 — вопрос Claude («Закоммитить и отправить?»).
        // Без загрузки ПК — вопрос виден всё время.
        NotchItem TickerItem() {
            if (!Attention) return null;
            NotchItem best = null;
            foreach (NotchItem it in NeedOrder()) if (NeedsYou(it) && !string.IsNullOrEmpty(it.Ask)) { best = it; break; }   // вопрос того, кто ждёт дольше (он и главный)
            if (best == null) return null;
            if (ShowStats && Animate && (T % 15f) >= 5f) return null;
            return best;
        }

        Rectangle PaintTicker(Graphics g, int h, int left, NotchItem it) {
            int right = lay.Width - theme.S(16) - theme.S(70);
            int avail = Math.Max(theme.S(60), right - left);
            // Ждут несколько — сколько, впереди вопроса: «2 ждут · Какой выбираем?» (обрезается конец вопроса, не счёт).
            int waiting = 0;
            foreach (NotchItem q in items) if (Bucket(q) == "need") waiting++;
            string text = waiting > 1 ? waiting + " " + (waiting % 10 == 1 && waiting % 100 != 11 ? "ждёт" : "ждут") + " \u00B7 " + it.Ask : it.Ask;
            int tw = Math.Min(avail, TextRenderer.MeasureText(text, fBold).Width);
            int x = Math.Max(left, (lay.Width - tw) / 2);
            if (x + tw > right) x = Math.Max(left, right - tw);
            // Плавно проявляется и гаснет в начале и в конце показа.
            float ph = T % 15f, fade = 1f;
            if (ShowStats && Animate) fade = Math.Min(1f, Math.Min(ph / 0.35f, (5f - ph) / 0.35f));
            Color c = Draw.Mix(Pal(0x1A1A1C), Fg, Math.Max(0, Math.Min(1, fade)));
            Rectangle r = new Rectangle(x, 0, tw, h);
            TextRenderer.DrawText(g, text, fBold, r, c, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            return r;
        }

        // Свечение по краю свёрнутой шторки цвета статуса того, кто ждёт: янтарное — разрешение, красное — ошибка,
        // голубое — вопрос. Пульсирует; первые минуты едва заметно, к GlowFullSeconds — в полную силу.
        void PaintGlow(Graphics g, int h) {
            if (!Attention) return;
            NotchItem gi = GlowItem();
            if (gi == null) return;
            float amp = 0.3f + 0.7f * (float)Math.Max(0, Math.Min(1, WaitAge(gi) / GlowFullSeconds));
            float pulse = Animate ? 0.5f + 0.5f * (float)Math.Sin(T * Math.PI * 2 / 1.8) : 0.6f;
            Color c = gi.State == "error" ? Pal(0xFF453A) : gi.State == "permission" ? Pal(0xFF9F0A) : Pal(0x64D2FF);
            int a = (int)(255 * amp * (0.25f + 0.75f * pulse));
            float R = Math.Max(4, CornerRadius);
            SmoothingMode sm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Верх прямоугольника — над шторкой (у края экрана): видны только бока и низ со скруглениями.
            using (GraphicsPath p = Draw.Round(new RectangleF(1.5f, -R - 2, lay.Width - 3, h + R + 0.5f), R)) {
                using (Pen soft = new Pen(Color.FromArgb(Math.Max(0, Math.Min(255, a / 4)), c), theme.S(6))) g.DrawPath(soft, p);
                using (Pen line = new Pen(Color.FromArgb(Math.Max(0, Math.Min(255, a)), c), Math.Max(1.5f, theme.S(2)))) g.DrawPath(line, p);
            }
            g.SmoothingMode = sm;
        }

        // Загрузка ПК по центру свёрнутой шторки: три колонки «значение / подпись» — ЦП, ГП, ОЗУ. Высокая загрузка —
        // янтарным (от 70 %) или красным (от 90 %); нет данных — «—». В подписи ЦП и ГП — температура, если известна
        // (горячо — подпись янтарная или красная). Возвращает занятый прямоугольник.
        Rectangle PaintStats(Graphics g, int h) {
            float cpu = SysStats.Cpu, gpu = SysStats.Gpu, mem = SysStats.MemUsedGb, memTotal = SysStats.MemTotalGb;
            string[] vals = {
                cpu < 0 ? "—" : ((int)Math.Round(cpu)) + " %",
                gpu < 0 ? "—" : ((int)Math.Round(gpu)) + " %",
                mem < 0 ? "—" : mem.ToString(mem < 100 ? "0.0" : "0", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + " ГБ"
            };
            // Температура — в подписи: «ЦП 52°», «ГП 64°» (если её удаётся узнать).
            float cpuT = SysStats.CpuTemp, gpuT = SysStats.GpuTemp;
            string[] labels = { cpuT > 0 ? "ЦП " + (int)Math.Round(cpuT) + "°" : "ЦП", gpuT > 0 ? "ГП " + (int)Math.Round(gpuT) + "°" : "ГП", "ОЗУ" };
            float[] temp = { cpuT, gpuT, -1 };
            float memPct = mem >= 0 && memTotal > 0 ? mem / memTotal * 100f : -1;
            float[] load = { cpu, gpu, memPct };
            int colGap = theme.S(14);
            int[] w = new int[3];
            int total = 0;
            for (int i = 0; i < 3; i++) {
                w[i] = Math.Max(TextRenderer.MeasureText(vals[i], fBold).Width, TextRenderer.MeasureText(labels[i], fSmall).Width);
                total += w[i] + (i > 0 ? colGap : 0);
            }
            int x = (lay.Width - total) / 2;
            int vh = theme.S(16), lh = theme.S(13);
            int y = (h - vh - lh) / 2;
            int x0 = x;
            for (int i = 0; i < 3; i++) {
                Color vc = load[i] >= 90 ? Pal(0xFF6961) : load[i] >= 70 ? Pal(0xFFB340) : Pal(0xE5E5EA);
                if (load[i] < 0) vc = MutedC;
                TextRenderer.DrawText(g, vals[i], fBold, new Rectangle(x, y, w[i], vh), vc, TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                // Горячо — подпись янтарная (от 80°) или красная (от 90°).
                Color lc = temp[i] >= 90 ? Pal(0xFF6961) : temp[i] >= 80 ? Pal(0xFFB340) : MutedC;
                TextRenderer.DrawText(g, labels[i], fSmall, new Rectangle(x, y + vh, w[i], lh), lc, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                x += w[i] + colGap;
            }
            return new Rectangle(x0, y, total, vh + lh);
        }

        // Полоска лимита: «5 часов · сброс в 14:05» слева, «осталось 62 %» справа, под ними — полоса остатка.
        void PaintLimit(Graphics g, Rectangle r, string name, float left, string detail) {
            bool hot = hover == "page:stats-limits";
            bool none = left < 0;
            float v = none ? 0 : Anim("lim:" + name, Math.Max(0, Math.Min(100, left)), 6f);
            // Цвет перетекает (зелёный → оранжевый у 25 %, → красный у 10 %), а не щёлкает на границе, пока полоса едет.
            Color c = none || LimitsStale ? Pal(0x636366)
                : v <= 12 ? Draw.Mix(Pal(0xFF453A), Pal(0xFFB340), Math.Max(0f, (v - 8f) / 4f))
                : v <= 25 ? Draw.Mix(Pal(0xFFB340), Pal(0x30D158), Math.Max(0f, Math.Min(1f, (v - 23f) / 4f)))
                : Draw.Mix(Pal(0xFFB340), Pal(0x30D158), Math.Min(1f, 0.5f + (v - 25f) / 4f));
            int lineH = theme.S(16), barH = theme.S(6);
            int ty = r.Y + theme.S(4), by = ty + lineH + theme.S(4);
            string pct = none ? "нет данных" : "осталось " + ((int)Math.Round(v)) + " %";
            int pw = TextRenderer.MeasureText(pct, fBold).Width;
            TextRenderer.DrawText(g, pct, fBold, new Rectangle(r.Right - pw, ty, pw, lineH), none ? MutedC : (hot ? Fg : Pal(0xE5E5EA)),
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            string label = string.IsNullOrEmpty(detail) ? name : name + " · " + detail;
            TextRenderer.DrawText(g, label, fSmall, new Rectangle(r.X, ty, Math.Max(0, r.Width - pw - theme.S(6)), lineH), hot ? Pal(0xC7C7CC) : MutedC,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            RectangleF bar = new RectangleF(r.X, by, r.Width, barH);
            RectangleF fillR = new RectangleF(bar.X, bar.Y, v > 0 ? Math.Max(barH, bar.Width * v / 100f) : 0, barH);
            BarSurface(g, bar, fillR, c);   // утопленная дорожка, заливка градиентом с бликом
            if (v > 0) {
                RectangleF fill = new RectangleF(bar.X, bar.Y, Math.Max(barH, bar.Width * v / 100f), barH);

                PaintLimitShine(g, fill);   // после раскрытия по полоске пробегает блик
            }
            Hit(r, "page:stats-limits");
        }

        void IconButtonAt(Graphics g, Rectangle r, string glyph, string id, bool active, string tip) { IconButtonAt(g, r, glyph, id, active, tip, true); }

        // activeBg = false — подложку выбранной рисует общая скользящая капсула (вкладки).
        void IconButtonAt(Graphics g, Rectangle r, string glyph, string id, bool active, string tip, bool activeBg) {
            float h = Hot(id), p = Press(id), a = Anim("tab:" + id, active ? 1f : 0f, 18f);
            float inset = p * theme.S(1.5f);
            RectangleF rr = new RectangleF(r.X + inset, r.Y + inset, r.Width - inset * 2, r.Height - inset * 2);
            float ab = activeBg ? a : 0f, hh = activeBg ? h : h * (1f - a);   // у выбранной вкладки подложка — капсула
            if (hh > 0.01f || ab > 0.01f) Draw.Fill(g, rr, rr.Height / 2f, Draw.Mix(Draw.Mix(Bg, Pal(0x1C1C1E), hh), Pal(0x2C2C2E), ab));
            PaintRipple(g, id, rr, rr.Height / 2f);
            TextRenderer.DrawText(g, glyph, fIcon, r, Draw.Mix(Pal(0xB0B0B5), Fg, Math.Max(a, h * 0.6f)),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            Hit(r, id);
            // Подсказка при наведении: значок без подписи — что за кнопка (R-7).
            if (!string.IsNullOrEmpty(tip)) { Rectangle tr = r; tr.Offset(origin); tips.Add(new KeyValuePair<Rectangle, string>(tr, tip)); }
        }

        void PaintExpanded(Graphics g) {
            int W = lay.Width, H = lay.Height, pad = theme.S(14), bs = theme.S(34), gap = theme.S(4);
            int y0 = theme.S(10), x = pad;
            // Страницы — слева; справа — звук и «закрыть»; между ними — полоски оставшихся лимитов.
            // Статистика — щелчком по полоскам лимитов (отдельной вкладки нет: на виду только нужное каждый день).
            string[,] tabs = { { "home", "\uE80F", "Сеансы" }, { "devices", "\uE772", "Устройства" }, { "settings", "\uE713", "Настройки" } };
            // Выбранная вкладка — одна капсула, переезжает на пружине (NotchJuice.cs).
            int activeX = -1;
            for (int i = 0; i < tabs.GetLength(0); i++) if (Page == tabs[i, 0] || (Page == "answer" && tabs[i, 0] == "home")) activeX = x + i * (bs + gap);
            PaintTabIndicator(g, activeX >= 0 ? activeX : x, y0, bs, activeX >= 0);
            for (int i = 0; i < tabs.GetLength(0); i++) { IconButtonAt(g, new Rectangle(x, y0, bs, bs), tabs[i, 1], "page:" + tabs[i, 0], Page == tabs[i, 0] || (Page == "answer" && tabs[i, 0] == "home"), tabs[i, 2], false); x += bs + gap; }
            int rx = W - pad;
            rx -= bs; IconButtonAt(g, new Rectangle(rx, y0, bs, bs), "\uE711", "close", false, "Свернуть (Esc)");
            rx -= bs + gap; IconButtonAt(g, new Rectangle(rx, y0, bs, bs), SoundOff ? "\uE74F" : "\uE767", "sound", false, SoundOff ? "Звук выключен — включить" : "Выключить звук");
            // Есть обновление — значок «скачать» с точкой: страница «Что нового» и кнопка «Обновить сейчас».
            if (UpdateAvailable) {
                rx -= bs + gap;
                Rectangle ur = new Rectangle(rx, y0, bs, bs);
                IconButtonAt(g, ur, "\uE896", "page:update", Page == "update", "Есть обновление");
                float dd = theme.S(8);
                using (SolidBrush dot = new SolidBrush(theme.Accent)) g.FillEllipse(dot, ur.Right - dd - theme.S(5), ur.Y + theme.S(5), dd, dd);
            }
            // Две полоски остатка лимитов; щелчок — статистика.
            int lx = x + theme.S(14), lr = rx - theme.S(16), lgap = theme.S(18);
            if (lr - lx > theme.S(160)) {
                int bw = (lr - lx - lgap) / 2;
                PaintLimit(g, new Rectangle(lx, y0, bw, bs), "5 ч", Left5, Detail5);
                PaintLimit(g, new Rectangle(lx + bw + lgap, y0, bw, bs), "Неделя", LeftWeek, DetailWeek);
            }
            int top = y0 + bs + theme.S(12);
            // Слева — карточка сеанса с маскотом, всегда; справа — выбранный пункт меню (на «Сеансах» — другие сеансы).
            int ch = H - top - pad, lw = SplitLeftWidth(W);
            Rectangle left = new Rectangle(pad, top, lw, ch), right = new Rectangle(pad * 2 + lw, top, W - pad * 3 - lw, ch);
            pageShotX = right.X - theme.S(4);
            Surface(g, left, theme.S(18), Pal(0x161618), 0f);   // материал вместо плоской заливки (NotchMaterial.cs)
            PaintMain(g, left);
            if (SessionPage) {
                Surface(g, right, theme.S(18), Pal(0x161618), 0f);
                PaintOthers(g, right);
                PaintDraggedChip(g);
            } else if (Page == "answer") {
                PaintAnswer(g, right);
            } else if (Page == "settings") {
                PaintSettings(g, right);
            } else if (Page == "report") {
                PaintReport(g, right);   // отчёт недели: маскот вручает листок
            } else if (Page == "update" && UpdateShowing) {
                PaintUpdateProgress(g, right);   // сценка обновления (NotchUpdate.cs)
            } else {
                PaintRows(g, right);
            }
            PaintNotice(g, W, H);
        }

        // --- «Настройки»: слева — разделы (заголовки строк), справа — строки выбранного раздела в две колонки ---
        public int SettingsSection;
        sealed class Section { public string Title; public readonly List<NotchRow> Rows = new List<NotchRow>(); }

        List<Section> Sections() {
            List<Section> list = new List<Section>();
            Section cur = null;
            foreach (NotchRow row in Rows("settings")) {
                if (row.Kind == "header") { cur = new Section { Title = row.Title }; list.Add(cur); continue; }
                if (cur == null) { cur = new Section { Title = "Общие" }; list.Add(cur); }
                cur.Rows.Add(row);
            }
            return list;
        }

        static string SectionIcon(string title) {
            switch (title) {
                case "Уведомления": return "\uEA8F";
                case "Ответы": return "\uE8BD";
                case "Тишина и голос": return "\uE708";   // луна — тихие часы
                case "Телефон": return "\uE8EA";
                case "Сеансы": return "\uE9D9";
                case "Шторка": return "\uE7F4";
                case "Маскоты": return "\uE76E";
                case "Система": return "\uE713";
                default: return "\uE712";
            }
        }

        int SidebarWidth { get { return theme.S(176); } }
        static bool FullWidth(NotchRow r) { return r.Kind == "note" || r.Kind == "device" || r.Kind == "chart"; }

        // Высота раздела в две колонки (полноширинные строки — на всю ширину).
        // Узко (правая часть шторки на небольшом экране) — одна колонка: подписи не обрезаются.
        bool TwoCols(int width) { return width >= theme.S(520); }

        int GridHeight(List<NotchRow> rows, int width) {
            bool two = TwoCols(width);
            int colW = two ? (width - theme.S(8)) / 2 : width, h = 0, i = 0;
            while (i < rows.Count) {
                if (FullWidth(rows[i])) { h += RowHeight(rows[i], width) + theme.S(8); i++; continue; }
                int rh = RowHeight(rows[i], colW);
                if (two && i + 1 < rows.Count && !FullWidth(rows[i + 1])) { rh = Math.Max(rh, RowHeight(rows[i + 1], colW)); i += 2; } else i++;
                h += rh + theme.S(8);
            }
            return Math.Max(0, h - theme.S(8));
        }

        // Высота страницы настроек — по самому большому разделу (и по боковому меню): при переключении разделов
        // шторка не прыгает.
        int SettingsHeight(int width) {
            List<Section> secs = Sections();
            int gw = width - SidebarWidth - theme.S(14), h = secs.Count * theme.S(40);
            foreach (Section s in secs) h = Math.Max(h, theme.S(30) + GridHeight(s.Rows, gw));
            return h;
        }

        void PaintSettings(Graphics g, Rectangle area) {
            List<Section> secs = Sections();
            if (secs.Count == 0) { TextRenderer.DrawText(g, "Загружаю…", fBody, area, MutedC, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix); return; }
            if (SettingsSection >= secs.Count || SettingsSection < 0) SettingsSection = 0;
            // Боковое меню.
            Rectangle side = new Rectangle(area.X, area.Y, SidebarWidth, area.Height);
            Surface(g, side, theme.S(16), Pal(0x131315), 0f);
            int iy = side.Y + theme.S(6), ih = theme.S(36);
            float selY = Anim("sidebar", side.Y + theme.S(6) + SettingsSection * (ih + theme.S(4)), 18f);
            Draw.Fill(g, new RectangleF(side.X + theme.S(6), selY, side.Width - theme.S(12), ih), theme.S(10), Pal(0x2C2C2E));
            for (int i = 0; i < secs.Count; i++) {
                Rectangle it = new Rectangle(side.X + theme.S(6), iy, side.Width - theme.S(12), ih);
                string id = "section:" + i;
                bool sel = i == SettingsSection;
                float hh = Hot(id);
                if (!sel && hh > 0.01f) Draw.Fill(g, it, theme.S(10), Color.FromArgb((int)(255 * hh), Pal(0x1C1C1E)));
                TextRenderer.DrawText(g, SectionIcon(secs[i].Title), fIconSmall, new Rectangle(it.X + theme.S(8), it.Y, theme.S(22), ih), sel ? Pal(0x0A84FF) : Pal(0x98989D),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, secs[i].Title, sel ? fBold : fBody, new Rectangle(it.X + theme.S(36), it.Y, it.Width - theme.S(40), ih), sel ? Fg : Pal(0xC7C7CC),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                Hit(it, id);
                iy += ih + theme.S(4);
            }
            // Раздел: заголовок и строки в две колонки.
            Section s = secs[SettingsSection];
            Rectangle body = new Rectangle(side.Right + theme.S(14), area.Y, area.Right - side.Right - theme.S(14), area.Height);
            TextRenderer.DrawText(g, s.Title, fTitle, new Rectangle(body.X + theme.S(4), body.Y, body.Width, theme.S(24)), Fg, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            Rectangle grid = new Rectangle(body.X, body.Y + theme.S(30), body.Width, body.Height - theme.S(30));
            viewHeight = grid.Height;
            contentHeight = GridHeight(s.Rows, grid.Width);
            int scroll = Scroll;
            Region old = g.Clip;
            g.SetClip(grid, CombineMode.Intersect);
            bool two = TwoCols(grid.Width);
            int colW = two ? (grid.Width - theme.S(8)) / 2 : grid.Width, y = grid.Y - scroll, idx = 0, line = 0;
            while (idx < s.Rows.Count) {
                NotchRow a = s.Rows[idx];
                if (FullWidth(a)) {
                    int fh = RowHeight(a, grid.Width);
                    PaintEntering(g, new Rectangle(grid.X, y, grid.Width, fh), line * 2, delegate (Rectangle rr) { PaintRow(g, a, rr, grid); });
                    y += fh + theme.S(8); idx++; line++; continue;
                }
                NotchRow b = two && idx + 1 < s.Rows.Count && !FullWidth(s.Rows[idx + 1]) ? s.Rows[idx + 1] : null;
                int rh = RowHeight(a, colW);
                if (b != null) rh = Math.Max(rh, RowHeight(b, colW));
                // Каскадом, правая колонка — чуть позже левой.
                PaintEntering(g, new Rectangle(grid.X, y, colW, rh), line * 2, delegate (Rectangle rr) { PaintRow(g, a, rr, grid); });
                if (b != null) PaintEntering(g, new Rectangle(grid.X + colW + theme.S(8), y, colW, rh), line * 2 + 1, delegate (Rectangle rr) { PaintRow(g, b, rr, grid); });
                y += rh + theme.S(8); idx += b != null ? 2 : 1; line++;
            }
            g.Clip = old; old.Dispose();   // g.Clip отдаёт копию — без Dispose регион GDI+ копится на каждом кадре
            if (contentHeight > grid.Height + theme.S(3) && !Resizing) {   // запас: округление в 1–2 px не включает полосу
                int th = Math.Max(theme.S(24), grid.Height * grid.Height / contentHeight);
                int ty = grid.Y + (int)((grid.Height - th) * (scroll / (float)Math.Max(1, contentHeight - grid.Height)));
                Draw.Fill(g, new RectangleF(grid.Right + theme.S(4), ty, theme.S(3), th), theme.S(1.5f), Color.FromArgb(120, 142, 142, 147));
            }
        }

        // --- Полный ответ: щелчок по карточке сеанса на главной ---

        int AnswerTextWidth(int width) { return width - theme.S(32); }

        string AnswerText(NotchItem it) {
            string full = Answer(it.Id);
            string text = !string.IsNullOrEmpty(full) ? full : it.Preview;
            if (!string.IsNullOrEmpty(it.RequestTitle)) text = it.RequestTitle + (string.IsNullOrEmpty(text) ? "" : "\n\n" + text);
            return string.IsNullOrEmpty(text) ? "Ответа пока нет." : text;
        }

        // Высота содержимого страницы ответа: заголовок, текст целиком, кнопки.
        public int AnswerContentHeight(int width) {
            NotchItem it = Selected;
            if (it == null) return theme.S(120);
            int text = TextRenderer.MeasureText(AnswerText(it), fBody, new Size(AnswerTextWidth(width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height;
            text += PaintFeed(null, it, 0, 0, AnswerTextWidth(width));
            return theme.S(56) + text + theme.S(16) + theme.S(52);
        }

        void PaintAnswer(Graphics g, Rectangle area) {
            NotchItem it = Selected;
            Surface(g, area, theme.S(18), Pal(0x161618), 0f);
            if (it == null) { TextRenderer.DrawText(g, "Сеансов нет", fBody, area, MutedC, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
            int pad = theme.S(16);
            // Заголовок: «назад», персонаж, название, статус.
            Rectangle back = new Rectangle(area.X + theme.S(10), area.Y + theme.S(10), theme.S(30), theme.S(30));
            Draw.Fill(g, back, back.Height / 2f, Draw.Mix(Pal(0x2C2C2E), Pal(0x3A3A3C), Hot("page:home")));
            TextRenderer.DrawText(g, "\uE72B", fIconSmall, back, Pal(0xC7C7CC), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            Hit(back, "page:home");
            float fh = theme.S(26), fw = fh * 1.3f;
            PaintFace(g, new RectangleF(back.Right + theme.S(10), area.Y + theme.S(12), fw, fh), it, true);
            int tx = back.Right + theme.S(10) + (int)fw + theme.S(10);
            TextRenderer.DrawText(g, it.Title, fTitle, new Rectangle(tx, area.Y + theme.S(8), area.Right - tx - pad, theme.S(20)), Fg, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, it.StateText, fSmall, new Rectangle(tx, area.Y + theme.S(28), area.Right - tx - pad, theme.S(18)), MutedC, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            Rectangle arrow = new Rectangle(area.Right - theme.S(40), area.Y + theme.S(12), theme.S(26), theme.S(26));
            Draw.Fill(g, arrow, arrow.Height / 2f, Draw.Mix(Pal(0x2C2C2E), Pal(0x3A3A3C), Hot("open")));
            TextRenderer.DrawText(g, "\uE8A7", fIconSmall, arrow, Pal(0xC7C7CC), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            Hit(arrow, "open");
            // Кнопки ответа — внизу, всегда видны.
            int barH = theme.S(52);
            Rectangle bar = new Rectangle(area.X, area.Bottom - barH, area.Width, barH);
            int bx = area.X + pad, by = bar.Y + theme.S(10), bhh = theme.S(30);
            if (it.Actions.Length == 0) {
                TextRenderer.DrawText(g, it.State == "working" ? "Claude работает — ответить можно, когда он закончит." : !string.IsNullOrEmpty(it.NoReply) ? it.NoReply : "Сейчас Claude не ждёт ответа.", fSmall,
                    new Rectangle(bx, bar.Y + theme.S(4), area.Width - pad * 2, barH - theme.S(8)), MutedC, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl);   // две строки: почему нельзя и где ответить
            }
            foreach (string a in it.Actions) {
                string[] p = a.Split('|');
                string id = p[0], text = p.Length > 1 ? p[1] : p[0], style = p.Length > 2 ? p[2] : "secondary";
                int bw = TextRenderer.MeasureText(text, fBold).Width + theme.S(24);
                if (bx + bw > area.Right - pad) break;
                Rectangle br = new Rectangle(bx, by, bw, bhh);
                PaintPill(g, br, text, style, "act:" + id);
                Hit(br, "act:" + id);
                bx += bw + theme.S(8);
            }
            if (CanTextReply(it)) PaintReplyField(g, new Rectangle(bx + theme.S(4), by, area.Right - pad - bx - theme.S(4), bhh));
            // Текст ответа целиком — с прокруткой колесом.
            Rectangle textArea = new Rectangle(area.X + pad, area.Y + theme.S(56), AnswerTextWidth(area.Width), bar.Y - area.Y - theme.S(60));
            string body = AnswerText(it);
            int ath = TextRenderer.MeasureText(body, fBody, new Size(textArea.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height;
            int th = ath + PaintFeed(null, it, textArea.X, 0, textArea.Width);
            viewHeight = textArea.Height; contentHeight = th;
            int scroll = Scroll;
            Region old = g.Clip;
            g.SetClip(textArea, CombineMode.Intersect);   // сужаем, а не заменяем: при сворачивании текст режется формой шторки
            TextRenderer.DrawText(g, body, fBody, new Rectangle(textArea.X, textArea.Y - scroll, textArea.Width, ath + theme.S(4)), Pal(0xE5E5EA), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
            PaintFeed(g, it, textArea.X, textArea.Y - scroll + ath, textArea.Width);
            g.Clip = old; old.Dispose();   // g.Clip отдаёт копию — без Dispose регион GDI+ копится на каждом кадре
            if (th > textArea.Height + theme.S(3) && !Resizing) {
                int sh = Math.Max(theme.S(24), textArea.Height * textArea.Height / th);
                int sy = textArea.Y + (int)((textArea.Height - sh) * (scroll / (float)Math.Max(1, th - textArea.Height)));
                Draw.Fill(g, new RectangleF(area.Right - theme.S(8), sy, theme.S(3), sh), theme.S(1.5f), Color.FromArgb(120, 142, 142, 147));
            }
        }

        void PaintMain(Graphics g, Rectangle r) {
            NotchItem it = Selected;
            if (it != null) {
                if (hover == "answer") Draw.Fill(g, r, theme.S(18), Color.FromArgb(Light ? 10 : 9, Fg));   // наведение — лёгкая подсветка поверх материала
                Hit(r, "answer");   // щелчок по карточке — полный ответ и варианты ответа
            }
            if (it == null) {
                PaintFace(g, new RectangleF(r.X + theme.S(18), r.Y + (r.Height - theme.S(64)) / 2f, theme.S(84), theme.S(64)), null, false, true);
                TextRenderer.DrawText(g, "Сеансов нет", fTitle, new Rectangle(r.X + theme.S(120), r.Y, r.Width - theme.S(130), r.Height / 2), Fg, TextFormatFlags.Bottom | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, "Начните работу в Claude Code — сеанс появится здесь.", fSmall, new Rectangle(r.X + theme.S(120), r.Y + r.Height / 2 + theme.S(4), r.Width - theme.S(130), r.Height / 2), MutedC, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                return;
            }
            PaintDropRing(g, new RectangleF(r.X, r.Y, r.Width, r.Height), it.Id);
            int waitW = PaintMainWait(g, it, r.Right - theme.S(50), r.Y + theme.S(11));   // отступ до кнопки «открыть»
            int fw = theme.S(96), fh = theme.S(74);
            if (it.Actions.Length > 0 && r.Height < theme.S(150)) { fw = theme.S(66); fh = theme.S(50); }
            PaintFace(g, FlyRect(it, new RectangleF(r.X + theme.S(16), r.Y + theme.S(16), fw, fh)), it, true, true);
            int tx = r.X + theme.S(16) + fw + theme.S(16), tw = r.Right - tx - theme.S(44);
            int y = r.Y + theme.S(12);   // сетка 4 px (R-4)
            // Заголовок — крупнее остального (Display 14 pt, R-3): имя сеанса читается первым.
            // Строка заголовка — до плашки «ждёт …» (с отступом), а не под неё.
            int rowW = waitW > 0 ? Math.Max(theme.S(60), r.Right - theme.S(50) - waitW - theme.S(12) - tx) : tw;
            int titleW = Math.Min(rowW, TextRenderer.MeasureText(it.Title, fCard).Width);
            TextRenderer.DrawText(g, it.Title, fCard, new Rectangle(tx, y, titleW + 2, theme.S(28)), Fg, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            bool metaInTitle = !string.IsNullOrEmpty(it.Meta) && titleW + theme.S(12) + TextRenderer.MeasureText(it.Meta, fBody).Width <= rowW;
            if (metaInTitle)
                TextRenderer.DrawText(g, it.Meta, fBody, new Rectangle(tx + titleW + theme.S(12), y, rowW - titleW - theme.S(12), theme.S(28)), MutedC, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            y += theme.S(28);
            float d = theme.S(7);
            GlowDot(g, tx + d / 2, y + theme.S(10), d, TrayDot.ColorFor(Bucket(it) == "need" && it.State == "waiting" ? "permission" : it.State));   // точка статуса со свечением; ждёт вас — оранжевая
            // «Терминал / Приложение» не поместилось рядом с названием — в строку статуса.
            string stateLine = metaInTitle || string.IsNullOrEmpty(it.Meta) ? it.StateText : it.StateText + "  \u00B7  " + it.Meta;
            SwapText(g, "main:state", stateLine, fBody, new Rectangle(tx + theme.S(13), y, tw - theme.S(13), theme.S(20)), Pal(0xAEAEB2), TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);   // статус сменился — перетекает
            y += theme.S(24);
            string body = !string.IsNullOrEmpty(it.RequestTitle) ? it.RequestTitle : it.Preview;
            int lines = 2;
            bool field = CanTextReply(it);   // ответ текстом — прямо в карточке, без перехода на страницу ответа
            int bottomReserve = it.Actions.Length > 0 || field ? theme.S(44) : theme.S(28);
            int bh = Math.Max(0, Math.Min(r.Bottom - bottomReserve - y, TextRenderer.MeasureText("Ag", fSmall).Height * lines));
            // Карточка вытянулась рядом с высокой страницей — под маскотом на всю ширину полный ответ, за ним лента
            // сеанса: свободное место заполнено, а не пустует.
            bool tall = r.Height > theme.S(220);
            if (tall) {
                int fy = Math.Max(y + theme.S(4), r.Y + theme.S(16) + fh + theme.S(14));
                Rectangle ta = new Rectangle(r.X + theme.S(16), fy, r.Width - theme.S(32), r.Bottom - bottomReserve - theme.S(12) - fy);
                if (ta.Height > theme.S(20)) {
                    using (Pen sep = new Pen(Pal(0x2C2C2E))) g.DrawLine(sep, ta.X, ta.Y - theme.S(7), ta.Right, ta.Y - theme.S(7));
                    string full = AnswerText(it);
                    TextFormatFlags wf = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
                    int th = TextRenderer.MeasureText(full, fBody, new Size(ta.Width, int.MaxValue), wf).Height;
                    Region oldClip = g.Clip;
                    g.SetClip(ta, CombineMode.Intersect);
                    if (th <= ta.Height) {
                        TextRenderer.DrawText(g, full, fBody, new Rectangle(ta.X, ta.Y, ta.Width, th + theme.S(2)), Pal(0xD1D1D6), wf);
                        PaintFeed(g, it, ta.X, ta.Y + th, ta.Width);   // что сеанс делал — сколько поместится
                    } else {
                        int lh = TextRenderer.MeasureText("Ag", fBody).Height, fit = Math.Max(1, ta.Height / lh) * lh;
                        TextRenderer.DrawText(g, full, fBody, new Rectangle(ta.X, ta.Y, ta.Width, fit), Pal(0xD1D1D6), wf | TextFormatFlags.EndEllipsis);
                    }
                    g.Clip = oldClip; oldClip.Dispose();
                }
            }
            if (!tall && !string.IsNullOrEmpty(body) && bh > 0)
                TextRenderer.DrawText(g, body, fSmall, new Rectangle(tx, y, tw + theme.S(30), bh), Pal(0x98989D), TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl);
            if (it.Actions.Length > 0) {
                int bx = r.X + theme.S(16), by = r.Bottom - theme.S(38), bhh = theme.S(28);
                string dismiss = null;
                // Кнопки и поле ответа не помещаются в строку (варианты длинные) — кнопки строкой выше, поле — во всю ширину.
                int pillsW = 0;
                foreach (string a in it.Actions) {
                    string[] p = a.Split('|'); string id = p[0];
                    if ((field && (id == "reply-custom" || id == "answer-custom")) || id == "dismiss") continue;
                    pillsW += TextRenderer.MeasureText(p.Length > 1 ? p[1] : p[0], fBold).Width + theme.S(22) + theme.S(6);
                }
                int fieldY = by;
                if (field && pillsW > 0 && r.Right - theme.S(16) - (bx + pillsW) < theme.S(160)) by -= bhh + theme.S(8);
                foreach (string a in it.Actions) {
                    string[] p = a.Split('|');
                    string id = p[0], text = p.Length > 1 ? p[1] : p[0], style = p.Length > 2 ? p[2] : "secondary";
                    if (field && (id == "reply-custom" || id == "answer-custom")) continue;   // «Свой…» — это поле рядом
                    if (id == "dismiss") { dismiss = text; continue; }                        // «Не нужно» — ссылкой над кнопками
                    int bw = TextRenderer.MeasureText(text, fBold).Width + theme.S(22);
                    if (bx + bw > r.Right - theme.S(12)) break;
                    Rectangle br = new Rectangle(bx, by, bw, bhh);
                    PaintPill(g, br, text, style, "act:" + id);
                    Hit(br, "act:" + id);
                    bx += bw + theme.S(6);
                }
                int aw = PaintAllowAll(g, it, bx, by, bhh, r.Right - theme.S(12));
                // Узкая карточка: «Разрешить все» — строкой выше, под маскотом.
                if (aw == 0) PaintAllowAll(g, it, r.X + theme.S(16), by - bhh - theme.S(6), bhh, r.Right - theme.S(12));
                else bx += aw;
                if (field && fieldY != by) PaintReplyField(g, new Rectangle(r.X + theme.S(16), fieldY, r.Width - theme.S(32), bhh));
                else if (field) PaintReplyField(g, new Rectangle(bx + theme.S(2), by, r.Right - theme.S(16) - bx - theme.S(2), bhh));   // уже 120 px — не рисуется
                if (dismiss != null) {
                    // «Не нужно» — справа над кнопками: сеанс уходит из «Ждёт вас» до нового вопроса.
                    int dw = TextRenderer.MeasureText(dismiss, fSmall).Width + theme.S(18) + theme.S(14);
                    PaintLinkChip(g, r.Right - theme.S(14) - dw, by - theme.S(22) - theme.S(8), r.Right - theme.S(12), "act:dismiss", "\uE711", dismiss, MutedC);
                }
            } else if (field) {
                PaintReplyField(g, new Rectangle(r.X + theme.S(16), r.Bottom - theme.S(42), r.Width - theme.S(32), theme.S(30)));
                // Изменения в файлах и очередь — капсулы-ссылки над полем ответа.
                int cy = r.Bottom - theme.S(74), ccx = r.X + theme.S(16);
                if (!string.IsNullOrEmpty(it.Changes)) ccx += PaintLinkChip(g, ccx, cy, r.Right - theme.S(12), "page:changes", "", it.Changes, Pal(0x30D158));
                if (it.Queued > 0) PaintLinkChip(g, ccx, cy, r.Right - theme.S(12), "page:queue", "", "Очередь: " + it.Queued, theme.Accent);
            } else {
                bool chips = !string.IsNullOrEmpty(it.Changes) || it.Queued > 0;
                int oy = r.Bottom - theme.S(32), cx = r.X + theme.S(16);
                // Изменения в файлах и очередь заданий — капсулы-ссылки внизу от левого края (под маскотом);
                // «Ответ ›» — после них, если осталось место (вся карточка и так открывает ответ).
                if (!string.IsNullOrEmpty(it.Changes)) cx += PaintLinkChip(g, cx, oy, r.Right - theme.S(12), "page:changes", "", it.Changes, Pal(0x30D158));
                if (it.Queued > 0) cx += PaintLinkChip(g, cx, oy, r.Right - theme.S(12), "page:queue", "", "Очередь: " + it.Queued, theme.Accent);
                string open = chips ? "Ответ  ›" : "Полный ответ  ›";
                int ox = chips ? cx + theme.S(6) : (tall ? r.X + theme.S(16) : tx), ow = TextRenderer.MeasureText(open, fBold).Width;
                if (ox + ow <= r.Right - theme.S(12))
                    TextRenderer.DrawText(g, open, fBold, new Rectangle(ox, oy, ow, theme.S(22)), hover == "answer" ? Fg : Pal(0xD1D1D6), TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
            Rectangle arrow = new Rectangle(r.Right - theme.S(36), r.Y + theme.S(10), theme.S(26), theme.S(26));
            Draw.Fill(g, arrow, arrow.Height / 2f, Draw.Mix(Pal(0x2C2C2E), Pal(0x3A3A3C), Hot("open")));
            TextRenderer.DrawText(g, "", fIconSmall, arrow, Pal(0xC7C7CC), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            Hit(arrow, "open");
        }

        void PaintSelect(Graphics g, Rectangle br, string text, string id) {
            float rad = theme.S(8), h = Hot(id), pr = Press(id);
            Draw.Fill(g, br, rad, Draw.Mix(Draw.Mix(Pal(0x2C2C2E), Pal(0x3A3A3C), h), Bg, 0.15f * pr));
            using (GraphicsPath path = Draw.Round(new RectangleF(br.X + 0.5f, br.Y + 0.5f, br.Width - 1, br.Height - 1), rad))
            using (Pen border = new Pen(Draw.Mix(Pal(0x48484A), Pal(0x6A6A6E), h)))
                g.DrawPath(border, path);
            int chev = theme.S(26);
            TextRenderer.DrawText(g, text, fBody, new Rectangle(br.X + theme.S(12), br.Y, br.Width - theme.S(12) - chev, br.Height), Fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            // Стрелка вниз — как у системного выпадающего списка.
            float cx = br.Right - chev / 2f - theme.S(2), cy = br.Y + br.Height / 2f, w = theme.S(4.5f);
            using (Pen p = new Pen(Pal(0xAEAEB2), theme.S(1.6f))) {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new PointF[] { new PointF(cx - w, cy - w / 2), new PointF(cx, cy + w / 2), new PointF(cx + w, cy - w / 2) });
            }
        }

        // Группа сеанса в списке: need — ждёт вас (разрешение, ошибка, вопрос в конце ответа), work — работает,
        // done — закончил и ничего не спросил, off — устройство сеанса не на связи (что там сейчас, неизвестно).
        public static string Bucket(NotchItem it) {
            if (it == null) return "done";
            if (it.Offline) return "off";
            // Ошибка без ожидания (вы нажали «Не нужно» или уже видели) — не «ждёт вас».
            if (it.State == "permission" || it.WaitSince > 0) return "need";
            if (it.State == "working" || it.State == "stalled") return "work";
            return "done";
        }

        // Высота списка сеансов справа на главной — по той же раскладке, что PaintOthers.
        public int HomeListHeight() {
            NotchItem sel = Selected;
            int h = theme.S(12) * 2, n = 0;
            if (SearchActive) h += theme.S(38);
            foreach (string b in new string[] { "need", "work", "done", "off" }) {
                int c = 0;
                foreach (NotchItem it in items) if ((sel == null || it.Id != sel.Id) && Matches(it) && Bucket(it) == b) c++;
                if (c == 0) continue;
                h += theme.S(24) + c * (theme.S(50) + theme.S(6)) + theme.S(4);
                n += c;
            }
            return n == 0 ? 0 : h;
        }

        static string BucketTitle(string b) { return b == "need" ? "Ждёт вас" : b == "work" ? "Работает" : b == "off" ? "Нет связи" : "Готово"; }
        static string BucketState(string b) { return b == "need" ? "permission" : b == "work" ? "working" : b == "off" ? "none" : "waiting"; }

        // Справа на главной — все остальные сеансы, по группам «Ждёт вас», «Работает», «Готово»: строка — маскот,
        // имя, где идёт (устройство или «Терминал / Приложение») и одной строкой что происходит (вопрос, статус
        // или начало ответа). Щелчок — сеанс переезжает влево, там ответ.
        void PaintOthers(Graphics g, Rectangle r) {
            NotchItem sel = Selected;
            int pad = theme.S(12), rowH = theme.S(50), gap = theme.S(6), headH = theme.S(24);
            int x = r.X + pad, y = r.Y + pad, w = r.Width - pad * 2;
            y += PaintSearchField(g, new Rectangle(x, y, w, 0));   // поиск (Ctrl+F)
            List<NotchItem> order = new List<NotchItem>(items);
            if (chipDragging && chipDrag != null) {
                int from = order.FindIndex(delegate (NotchItem q) { return q.Id == chipDrag; });
                if (from >= 0) {
                    NotchItem d = order[from]; order.RemoveAt(from);
                    string before = DropTarget(chipDragPos, chipDrag);
                    int to = before == null ? order.Count : order.FindIndex(delegate (NotchItem q) { return q.Id == before; });
                    order.Insert(to < 0 ? order.Count : to, d);
                }
            }
            chipSlots.Clear();
            int shown = 0, total = 0;
            foreach (string b in new string[] { "need", "work", "done", "off" }) {
                List<NotchItem> grp = new List<NotchItem>();
                foreach (NotchItem it in order) if ((sel == null || it.Id != sel.Id) && Matches(it) && Bucket(it) == b) grp.Add(it);
                if (grp.Count == 0) continue;
                if (b == "need") SortByWait(grp);   // ждёт вас — дольше ждущие сверху
                total += grp.Count;
                if (y + headH + rowH > r.Bottom - pad + 1) continue;
                // Заголовок группы: точка цвета статуса, название и сколько.
                float d = theme.S(6);
                GlowDot(g, x + theme.S(6) + d / 2, y + headH / 2f, d, TrayDot.ColorFor(BucketState(b)));
                string head = BucketTitle(b) + "  " + grp.Count;
                TextRenderer.DrawText(g, head, fHeader, new Rectangle(x + theme.S(16), y, w - theme.S(16), headH), b == "need" ? Fg : MutedC,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                y += headH;
                foreach (NotchItem it in grp) {
                    if (y + rowH > r.Bottom - pad + 1) break;
                    PaintSessionRow(g, it, new Rectangle(x, y, w, rowH), b);
                    shown++;
                    y += rowH + gap;
                }
                y += theme.S(4);
            }
            if (total == 0) PaintOthersEmpty(g, r, SearchActive && search.Length > 0);   // маскот спит или ищет (NotchMaterial.cs)
            else if (shown < total) TextRenderer.DrawText(g, "ещё " + (total - shown), fSmall, new Rectangle(r.X, r.Bottom - theme.S(22), r.Width - pad, theme.S(18)), MutedC, TextFormatFlags.Right | TextFormatFlags.NoPrefix);
        }

        void PaintSessionRow(Graphics g, NotchItem it, Rectangle target, string bucket) {
            Rectangle row = new Rectangle((int)Math.Round(Anim("cx:" + it.Id, target.X, 18f)), (int)Math.Round(Anim("cy:" + it.Id, target.Y, 18f)), target.Width, target.Height);
            Rectangle slotW = target; slotW.Offset(origin);
            chipSlots.Add(new KeyValuePair<string, Rectangle>(it.Id, slotW));
            float rad = theme.S(14);
            if (chipDragging && chipDrag == it.Id) {
                using (Pen ph = new Pen(Pal(0x3A3A3C), Math.Max(1f, theme.S(1.2f)))) {
                    ph.DashStyle = DashStyle.Dash;
                    using (GraphicsPath pp = Draw.Round(new RectangleF(target.X + 0.5f, target.Y + 0.5f, target.Width - 1, target.Height - 1), rad)) g.DrawPath(ph, pp);
                }
                return;
            }
            bool hot = hover == "item:" + it.Id || hover == "remove:" + it.Id;
            float hh = Math.Max(Hot("item:" + it.Id), Hot("remove:" + it.Id)), pr = Press("item:" + it.Id);
            RectangleF rr = RectangleF.Inflate(row, -pr * theme.S(1.5f), -pr * theme.S(1.5f));
            Surface(g, rr, rad, Draw.Mix(Pal(0x1E1E21), Pal(0x2A2A2E), hh), 1f);
            PaintWaitTint(g, rr, it);
            PaintDropRing(g, rr, it.Id);
            float fh = row.Height * 0.6f, fw = fh * 1.3f;
            PaintFace(g, new RectangleF(row.X + theme.S(8), row.Y + (row.Height - fh) / 2, fw, fh), it, false);
            int tx = row.X + theme.S(8) + (int)fw + theme.S(10), right = row.Right - theme.S(14);
            // Крестик — только при наведении: убрать сеанс из списка (вернётся, если в нём что-то произойдёт).
            int xs = theme.S(22);
            Rectangle xr = new Rectangle(row.Right - theme.S(8) - xs, row.Y + (row.Height - xs) / 2, xs, xs);
            if (hot) {
                bool xhot = hover == "remove:" + it.Id;
                if (xhot) Draw.Fill(g, xr, xs / 2f, Pal(0x3A3A3C));
                TextRenderer.DrawText(g, "", fIconSmall, xr, xhot ? Fg : Pal(0x98989D), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                right = xr.X - theme.S(6);
            }
            int top = row.Y + theme.S(7), lineH = theme.S(19);
            // Строка 1: имя (звёздочка у закреплённого) и справа — где идёт; ждёт вас — сколько.
            string where = it.Meta ?? "";
            int waitW = hot ? 0 : PaintWaitLabel(g, it, right, top, lineH);
            int metaR = right - (waitW > 0 ? waitW + theme.S(8) : 0);
            int metaW = string.IsNullOrEmpty(where) ? 0 : Math.Min((metaR - tx) / 2, TextRenderer.MeasureText(where, fSmall).Width + theme.S(2));
            if (metaW > 0) TextRenderer.DrawText(g, where, fSmall, new Rectangle(metaR - metaW, top, metaW, lineH), HintC, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            int nameX = tx + PaintPinStar(g, it, tx, top, lineH);
            TextRenderer.DrawText(g, it.Title, fBold, new Rectangle(nameX, top, Math.Max(0, metaR - metaW - theme.S(8) - nameX), lineH), Pal(0xE5E5EA),
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            // Строка 2: что происходит — вопрос, статус или начало ответа.
            string line;
            if (bucket == "need") line = !string.IsNullOrEmpty(it.Ask) ? it.Ask : it.StateText;
            else if (bucket == "work") line = it.StateText;
            else line = string.IsNullOrEmpty(it.Preview) ? it.StateText : FirstLine(it.Preview);
            Color lc = bucket == "need" ? StateTextColor(it.State == "error" ? "error" : "permission") : MutedC;
            SwapText(g, "chip:" + it.Id, line ?? "", fSmall, new Rectangle(tx, top + lineH, right - tx, theme.S(17)), lc,
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            Hit(row, "item:" + it.Id);
            Hit(xr, "remove:" + it.Id);   // добавлен позже — важнее строки (крестик виден при наведении)
        }

        static string FirstLine(string s) {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim();
            int n = s.IndexOfAny(new char[] { '\r', '\n' });
            return n >= 0 ? s.Substring(0, n).Trim() : s;
        }

        // --- Страницы-списки: «Статистика», «Устройства», «Настройки» ---

        int RowHeight(NotchRow row, int width) {
            switch (row.Kind) {
                case "header": return theme.S(30);
                case "chart": return theme.S(156);
                case "timeline": return theme.S(92) + Math.Max(1, row.Labels.Length) * theme.S(24);
                case "note": return Math.Min(theme.S(60), TextRenderer.MeasureText(row.Title, fSmall, new Size(width - theme.S(8), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + theme.S(10));
                default:
                    if (string.IsNullOrEmpty(row.Subtitle)) return theme.S(44);
                    return SubtitleLines(row, width) > 1 ? theme.S(70) : theme.S(56);
            }
        }

        // Ширина правой части строки (тумблер, выбор, кнопка, значение, действия) — для раскладки текста.
        int RightWidth(NotchRow row, int width) {
            switch (row.Kind) {
                case "switch": return theme.S(52);
                case "choice": return Math.Min(width / 2, Math.Max(theme.S(100), TextRenderer.MeasureText(row.Value, fBody).Width + theme.S(56))) + theme.S(10);
                case "button": return Math.Min(width / 2, TextRenderer.MeasureText(row.Value, fBold).Width + theme.S(24)) + theme.S(10);
                case "device": {
                    int w = 0;
                    foreach (string a in row.Actions) { string[] p = a.Split('|'); w += TextRenderer.MeasureText(p.Length > 1 ? p[1] : p[0], fBold).Width + theme.S(26); }
                    return w;
                }
                default: return string.IsNullOrEmpty(row.Value) ? 0 : Math.Min(width / 2, TextRenderer.MeasureText(row.Value, fBody).Width + theme.S(4)) + theme.S(10);
            }
        }

        int TextWidth(NotchRow row, int width) {
            int w = width - theme.S(14) * 2 - RightWidth(row, width) - (string.IsNullOrEmpty(row.Dot) ? 0 : theme.S(16));
            return Math.Max(theme.S(40), w);
        }

        int SubtitleLines(NotchRow row, int width) {
            if (string.IsNullOrEmpty(row.Subtitle) || fSmall == null) return 0;
            return TextRenderer.MeasureText(row.Subtitle, fSmall).Width <= TextWidth(row, width) ? 1 : 2;
        }

        public int ContentHeight(string page, int width) {
            if (page == "settings") return SettingsHeight(width);
            if (page == "update" && UpdateShowing) return theme.S(250);
            int h = 0;
            foreach (NotchRow row in Rows(page)) h += RowHeight(row, width) + (row.Kind == "header" ? 0 : theme.S(6));
            return h;
        }

        void PaintRows(Graphics g, Rectangle area) {
            NotchRow[] rows = Rows(Page);
            viewHeight = area.Height;
            contentHeight = ContentHeight(Page, area.Width);
            int scroll = Scroll;
            Region old = g.Clip;
            g.SetClip(area, CombineMode.Intersect);   // сужаем, а не заменяем: при сворачивании строки режутся формой шторки
            int y = area.Y - scroll;
            if (rows.Length == 0) TextRenderer.DrawText(g, "Загружаю…", fBody, area, MutedC, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            int vi = 0;
            foreach (NotchRow row in rows) {
                int h = RowHeight(row, area.Width);
                Rectangle r = new Rectangle(area.X, y, area.Width, h);
                if (r.Bottom >= area.Y && r.Top <= area.Bottom) { NotchRow cur = row; PaintEntering(g, r, vi++, delegate (Rectangle rr) { PaintRow(g, cur, rr, area); }); }   // въезжают каскадом
                y += h + (row.Kind == "header" ? 0 : theme.S(6));
            }
            g.Clip = old; old.Dispose();   // g.Clip отдаёт копию — без Dispose регион GDI+ копится на каждом кадре
            // Полоса прокрутки.
            if (contentHeight > area.Height + theme.S(3) && !Resizing) {
                int th = Math.Max(theme.S(24), area.Height * area.Height / contentHeight);
                int ty = area.Y + (int)((area.Height - th) * (scroll / (float)Math.Max(1, contentHeight - area.Height)));
                Draw.Fill(g, new RectangleF(area.Right + theme.S(4), ty, theme.S(3), th), theme.S(1.5f), Color.FromArgb(120, 142, 142, 147));
            }
        }

        int Scroll {
            get { int s; scrolls.TryGetValue(Page, out s); return ShownScroll(Math.Max(0, Math.Min(s, Math.Max(0, contentHeight - viewHeight)))); }
            set { scrolls[Page] = value; }
        }

        void PaintRow(Graphics g, NotchRow row, Rectangle r, Rectangle area) {
            if (row.Kind == "header") {
                TextRenderer.DrawText(g, row.Title.ToUpperInvariant(), fHeader, new Rectangle(r.X + theme.S(6), r.Y + theme.S(8), r.Width, r.Height - theme.S(8)), MutedC, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                return;
            }
            if (row.Kind == "note") {
                TextRenderer.DrawText(g, row.Title, fSmall, new Rectangle(r.X + theme.S(6), r.Y, r.Width - theme.S(8), r.Height), MutedC, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
                return;
            }
            string hitId = row.Kind == "switch" || row.Kind == "choice" ? "set:" + row.Key : (row.Kind == "button" || row.Kind == "link" ? "row:" + row.Key : null);
            bool hot = hitId != null && hover == hitId;
            Surface(g, r, theme.S(14), Draw.Mix(Draw.Mix(Pal(0x18181B), Pal(0x232327), Hot(hitId)), Pal(0x111113), Press(hitId)), 0.5f);
            PaintRipple(g, hitId, r, theme.S(14));
            if (row.Kind == "chart") { PaintChart(g, row, r); return; }
            if (row.Kind == "timeline") { PaintTimeline(g, row, r); return; }   // NotchJuice.cs
            int pad = theme.S(14), rightW = 0;
            // Правая часть: тумблер, выбор, кнопка, значение или действия устройства.
            if (row.Kind == "switch") {
                int sw = theme.S(42), sh = theme.S(24);
                Rectangle t = new Rectangle(r.Right - pad - sw, r.Y + (r.Height - sh) / 2, sw, sh);
                PaintSwitch(g, t, row.Key, row.On, hitId);
                rightW = sw + theme.S(10);
            } else if (row.Kind == "choice") {
                // Селект: значение слева, стрелка вниз справа; щелчок — выпадающий список под кнопкой.
                int bw = Math.Min(r.Width / 2, Math.Max(theme.S(100), TextRenderer.MeasureText(row.Value, fBody).Width + theme.S(56)));
                Rectangle b = new Rectangle(r.Right - pad - bw, r.Y + (r.Height - theme.S(30)) / 2, bw, theme.S(30));
                PaintSelect(g, b, row.Value, hitId);
                Rectangle a = b; a.Offset(origin);
                selectAnchors[hitId] = a;
                rightW = bw + theme.S(10);
            } else if (row.Kind == "button") {
                string text = row.Value;
                int bw = Math.Min(r.Width / 2, TextRenderer.MeasureText(text, fBold).Width + theme.S(24));
                Rectangle b = new Rectangle(r.Right - pad - bw, r.Y + (r.Height - theme.S(28)) / 2, bw, theme.S(28));
                PaintPill(g, b, text, "secondary", hitId);
                rightW = bw + theme.S(10);
            } else if (row.Kind == "device") {
                int bx = r.Right - pad;
                for (int i = row.Actions.Length - 1; i >= 0; i--) {
                    string[] p = row.Actions[i].Split('|');
                    string text = p.Length > 1 ? p[1] : p[0], style = p.Length > 2 ? p[2] : "secondary";
                    int bw = TextRenderer.MeasureText(text, fBold).Width + theme.S(20);
                    bx -= bw;
                    Rectangle b = new Rectangle(bx, r.Y + (r.Height - theme.S(26)) / 2, bw, theme.S(26));
                    string id = "row:" + row.Key + ":" + p[0];
                    PaintPill(g, b, text, style, id);
                    Hit(Rectangle.Intersect(b, area), id);
                    bx -= theme.S(6);
                }
                rightW = r.Right - pad - bx;
            } else if (row.Kind == "link") {
                int cw = theme.S(14);
                TextRenderer.DrawText(g, "\u203A", fTitle, new Rectangle(r.Right - pad - cw, r.Y, cw, r.Height), Draw.Mix(HintC, Fg, Hot(hitId) * 0.6f),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                int vw = string.IsNullOrEmpty(row.Value) ? 0 : TextRenderer.MeasureText(row.Value, fSmall).Width + theme.S(4);
                if (vw > 0) TextRenderer.DrawText(g, row.Value, fSmall, new Rectangle(r.Right - pad - cw - theme.S(6) - vw, r.Y, vw, r.Height), MutedC,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                rightW = cw + theme.S(10) + vw;
            } else if (!string.IsNullOrEmpty(row.Value)) {
                int vw = Math.Min(r.Width / 2, TextRenderer.MeasureText(row.Value, fBody).Width + theme.S(4));
                TextRenderer.DrawText(g, row.Value, fBody, new Rectangle(r.Right - pad - vw, r.Y, vw, r.Height), Pal(0xAEAEB2), TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                rightW = vw + theme.S(10);
            }
            int tx = r.X + pad;
            if (!string.IsNullOrEmpty(row.Dot)) {
                float d = theme.S(8);
                Color dc = row.Dot == "online" ? Pal(0x30D158) : TrayDot.ColorFor(row.Dot);
                using (SolidBrush b = new SolidBrush(dc)) g.FillEllipse(b, tx, r.Y + r.Height / 2f - d / 2, d, d);
                tx += theme.S(16);
            }
            int tw = Math.Max(theme.S(40), r.Right - pad - rightW - tx);
            if (string.IsNullOrEmpty(row.Subtitle)) {
                Rectangle tr = new Rectangle(tx, r.Y, tw, r.Height);
                TextRenderer.DrawText(g, row.Title, fBold, tr, Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                Tip(Rectangle.Intersect(tr, area), row.Title, fBold);
            } else {
                // Подпись в одну строку, а если не помещается — в две (строка выше); текст — по середине строки.
                bool two = SubtitleLines(row, r.Width) > 1;
                int subH = two ? theme.S(34) : theme.S(18), blockH = theme.S(20) + subH;
                int ty0 = r.Y + (r.Height - blockH) / 2;
                Rectangle tr = new Rectangle(tx, ty0, tw, theme.S(20)), sr = new Rectangle(tx, ty0 + theme.S(20), tw, subH);
                TextRenderer.DrawText(g, row.Title, fBold, tr, Fg, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, row.Subtitle, fSmall, sr, MutedC, TextFormatFlags.NoPrefix | (two ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine) | TextFormatFlags.EndEllipsis);
                Tip(Rectangle.Intersect(tr, area), row.Title, fBold);
                Tip(Rectangle.Intersect(sr, area), row.Subtitle, fSmall);
            }
            if (hitId != null) Hit(Rectangle.Intersect(r, area), hitId);
        }

        void PaintChart(Graphics g, NotchRow row, Rectangle r) {
            int n = row.Values.Length;
            if (n == 0) return;
            double max = 0; foreach (double v in row.Values) max = Math.Max(max, v);
            int pad = theme.S(16), labelH = theme.S(20), valueH = theme.S(16);
            int top = r.Y + pad + valueH, bottom = r.Bottom - pad - labelH;
            float slot = (r.Width - pad * 2) / (float)n, bw = Math.Min(theme.S(34), slot * 0.56f);
            for (int i = 0; i < n; i++) {
                float cx = r.X + pad + slot * i + slot / 2;
                float h = max > 0 ? (float)((bottom - top) * row.Values[i] / max) : 0;
                h = Math.Max(row.Values[i] > 0 ? theme.S(4) : theme.S(2), h) * BarGrow(i);   // вырастают по очереди
                bool hi = i == row.Highlight;
                Draw.Fill(g, new RectangleF(cx - bw / 2, bottom - h, bw, h), theme.S(5), hi ? theme.Accent : Pal(0x3A3A3C));
                if (i < row.ValueLabels.Length && row.Values[i] > 0)
                    TextRenderer.DrawText(g, row.ValueLabels[i], fSmall, new Rectangle((int)(cx - slot / 2), (int)(bottom - h) - valueH, (int)slot, valueH), hi ? Fg : MutedC, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                if (i < row.Labels.Length)
                    TextRenderer.DrawText(g, row.Labels[i], hi ? fBold : fSmall, new Rectangle((int)(cx - slot / 2), bottom + theme.S(4), (int)slot, labelH), hi ? Fg : MutedC, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
        }

        string HitAt(Point p) {
            for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].Key.Contains(p)) return hits[i].Value;
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e);
            string h0 = HitAt(e.Location);
            if (e.Button == MouseButtons.Left && h0 != "mascot") { pressed = h0; AddRipple(h0, e.Location); WakeUi(); Invalidate(); }
            FocusId = null;   // мышь — рамка фокуса клавиатуры больше не нужна
            ChipMouseDown(e, h0);
        }

        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            string h = HitAt(e.Location);
            if (ChipMouseMove(e)) return;      // тянут плашку сеанса
            if (h != hover) { hover = h; Cursor = h != null ? Cursors.Hand : Cursors.Default; Invalidate(); }
            UpdateTip(e.Location);
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); UpdateTip(new Point(-1, -1)); if (hover != null) { hover = null; Invalidate(); } }

        protected override void OnMouseWheel(MouseEventArgs e) {
            base.OnMouseWheel(e);
            if (!Expanded || SessionPage) return;
            int target; scrolls.TryGetValue(Page, out target);
            scrolls[Page] = Math.Max(0, Math.Min(target - e.Delta / 120 * theme.S(64), Math.Max(0, contentHeight - viewHeight)));
            WakeUi();
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e) {
            base.OnMouseUp(e);
            if (pressed != null) { pressed = null; WakeUi(); Invalidate(); }
            if (ChipMouseUp(e)) return;   // перенесли плашку сеанса
            string hit = HitAt(e.Location);
            if (e.Button == MouseButtons.Right) {
                // Правый щелчок по сеансу (плашка или большая карточка) — меню сеанса в трее.
                string id = null;
                if (hit != null && hit.StartsWith("item:")) id = hit.Substring(5);
                else if (hit != null && hit.StartsWith("remove:")) id = hit.Substring(7);
                else if (hit == "answer" || hit == "open") { NotchItem s = Selected; if (s != null) id = s.Id; }
                EventHandler<NotchEventArgs> h = Command;
                if (id != null && h != null) h(this, new NotchEventArgs("menu", id, null, PointToScreen(e.Location)));
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            ClickArea(hit, PointToScreen(e.Location));
        }

        // Щелчок по области: вкладки, выбор сеанса и раскрытие — здесь; остальное — событием Command (в очередь трея).
        public void ClickArea(string hit, Point p) {
            if (hit == null) return;
            NotchItem sel = Selected;
            string id = sel != null ? sel.Id : "";
            EventHandler<NotchEventArgs> h = Command;
            if (hit.StartsWith("section:")) {
                int si; if (int.TryParse(hit.Substring(8), out si)) { if (si != SettingsSection) { SnapPage(); MarkPageShown(false); } SettingsSection = si; ResetScroll("settings"); Invalidate(); }
                return;
            }
            if (hit.StartsWith("page:")) {
                string page = hit.Substring(5);
                if (page == "stats-limits") page = "stats";
                SetPage(page);
                if (h != null) h(this, new NotchEventArgs("page", id, page, p));
                return;
            }
            if (hit == "mascot") { MascotClick(); return; }
            if (ExtraClick(hit, p)) return;
            if (hit == "reply-field") {
                replyOn = true; searchOn = false;
                NotchForm nf = FindForm() as NotchForm; if (nf != null) nf.EnsureKeyboard();
                Invalidate(); return;
            }
            if (hit.StartsWith("qact:")) { QuickAnswer(hit.Substring(5), p); return; }
            if (hit.StartsWith("item:")) { SwitchTo(hit.Substring(5)); pickedAt = DateTime.UtcNow; Invalidate(); return; }
            if (hit.StartsWith("pick:")) {
                // Свёрнутая: щелчок по маскоту — раскрыть сразу на этом сеансе (печатать — сразу ответ ему).
                SwitchTo(hit.Substring(5)); pickedAt = DateTime.UtcNow;
                EventHandler<NotchEventArgs> pl = Local;
                if (pl != null) pl(this, new NotchEventArgs("expand", id, null, p));
                if (h != null) h(this, new NotchEventArgs("expand", id, null, p));
                NotchForm pf = FindForm() as NotchForm; if (pf != null) pf.EnsureKeyboard();
                return;
            }
            if (hit.StartsWith("remove:")) { if (h != null) h(this, new NotchEventArgs("remove", hit.Substring(7), null, p)); return; }
            if (hit == "expand" || hit == "close") {
                EventHandler<NotchEventArgs> l = Local;
                if (l != null) l(this, new NotchEventArgs(hit, id, null, p));
                if (h != null) h(this, new NotchEventArgs(hit, id, null, p));
                return;
            }
            if (hit == "answer") {
                ResetScroll("answer");
                SetPage("answer");
                if (h != null) h(this, new NotchEventArgs("page", id, "answer", p));
                return;
            }
            string kind = hit, action = null;
            if (hit.StartsWith("act:")) { kind = "action"; action = hit.Substring(4); MarkSent(action); }
            else if (hit.StartsWith("set:")) {
                kind = "set"; id = hit.Substring(4);
                // Селект: список — под левым краем кнопки и не уже её (ширина — в action).
                Rectangle a;
                if (selectAnchors.TryGetValue(hit, out a)) { p = PointToScreen(new Point(a.X, a.Bottom + theme.S(4))); action = a.Width.ToString(); }
            }
            else if (hit.StartsWith("row:")) {
                kind = "row";
                string rest = hit.Substring(4);
                int c = rest.IndexOf(':');
                if (c >= 0) { id = rest.Substring(0, c); action = rest.Substring(c + 1); } else { id = rest; }
            }
            else if (hit == "open-text") kind = "open";
            // Тумблер переключается сразу (трей запишет настройку и пришлёт строки заново).
            if (kind == "set") foreach (NotchRow row in Rows(Page)) {
                if (row.Key != id) continue;
                if (row.Kind == "switch") { row.On = !row.On; Invalidate(); }
            }
            if (h != null) h(this, new NotchEventArgs(kind, id, action, p));
        }

        public string[] HitIds() { string[] r = new string[hits.Count]; for (int i = 0; i < hits.Count; i++) r[i] = hits[i].Value; return r; }
    }

    // Окно шторки: без рамки, поверх всех окон, без кнопки на панели задач и без перехвата фокуса.
    // Прижато к верхнему краю выбранного монитора; нижние углы скруглены; размер меняется пружиной.
    public sealed partial class NotchForm : Form {
        public readonly NotchView View = new NotchView();
        readonly Timer spring = new Timer();
        readonly Timer outside = new Timer();
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        readonly float[] sw = new float[2], sh = new float[2];
        DateTime expandedAt = DateTime.MinValue;
        Size target;
        public Rectangle ScreenBounds = Screen.PrimaryScreen.Bounds;
        public string Position = "center";   // left | center | right
        public int Margin2 = 0;
        public bool Hold;                     // открыт диалог трея — щелчок мимо не сворачивает
        public bool Animating { get { return running; } }
        volatile bool running;
        System.Threading.Thread vsync;
        int vsyncGen;
        int VsyncGen { get { return System.Threading.Thread.VolatileRead(ref vsyncGen); } }

        public NotchForm() {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
            Text = "Claude Notifier — шторка";
            View.Dock = DockStyle.Fill;
            // Layered-окно с попиксельной прозрачностью: края шторки сглажены, вне фигуры окно прозрачно и
            // пропускает щелчки. Картинку окну отдаём сами (Present) — по каждой перерисовке панели.
            View.External = true;
            View.Outside = Color.Transparent;
            View.Invalidated += delegate (object s, InvalidateEventArgs e) {
                dirty = dirty.IsEmpty ? e.InvalidRect : Rectangle.Union(dirty, e.InvalidRect);
                if (!presentPending && IsHandleCreated) { presentPending = true; try { BeginInvoke((MethodInvoker)Present); } catch { presentPending = false; } }
            };
            VisibleChanged += delegate { if (Visible) { dirty = ClientRectangle; Present(); } };
            Controls.Add(View);
            spring.Interval = 8;
            spring.Tick += delegate {   // запасной путь, если синхронизация с экраном недоступна
                try { Step(); } catch (Exception e) { NotchHost.Report(e); try { StopSpring(); } catch { running = false; } }
            };
            View.PageChanged += delegate { if (View.Expanded) SetTargetSize(SizeFor(), true); };
            // Свёрнутой нужен другой размер (выдох, рост): пружиной, если окно видно; невидимому — сразу.
            View.CollapsedResize += delegate {
                if (View.Expanded) return;
                View.LayoutCollapsed = CollapsedSize();
                SetTargetSize(SizeFor(), Visible && Motion.Enabled);
            };
            View.Local += delegate (object s, NotchEventArgs e) { SetExpanded(e.Kind == "expand", e.Kind == "expand" ? "home" : null); };
            // Щелчок мимо раскрытой шторки сворачивает её (окно шторки фокус не берёт — проверяем кнопки мыши).
            outside.Interval = 80;
            outside.Tick += delegate { try { OutsideTick(); } catch (Exception e) { NotchHost.Report(e); } };
            outside.Start();
        }

        void OutsideTick() {
            {
                // Щелчок мимо нужно ловить только у раскрытой (каждые 80 мс); свёрнутой хватает раза в 0,8 с —
                // проверить, не перекрыло ли шторку другое окно «поверх всех».
                int wantOut = View.Expanded ? 80 : 800;
                if (outside.Interval != wantOut) { outside.Interval = wantOut; topTicks = 0; }
                // Пока открыт список, меню или диалог трея (Hold), шторка наверх не лезет — они должны быть выше.
                if (!View.Expanded || ++topTicks >= 10) { topTicks = 0; if (!Hold) RaiseToTop(); }
                if (!View.Expanded || Hold || (DateTime.UtcNow - expandedAt).TotalMilliseconds < 400) return;
                if (Control.MouseButtons == MouseButtons.None || ShapeOnScreen().Contains(NotchView.SafeCursor())) return;
                SetExpanded(false, null);
                RaiseCollapse();
            }
        }

        // Масштаб экрана (DPI / 96). Процесс system-DPI-aware (SetProcessDPIAware в трее): шрифты в пунктах
        // растут с DPI сами, а размеры в пикселях (Theme.S) — только через Scale. Без этого при 150 %
        // текст вылезал из строк и кнопок. При 100 % — ровно 1, всё как раньше.
        public static float ScreenScale() {
            float s = 1f;
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) s = g.DpiX / 96f; } catch { }
            return s > 0.5f && s < 8f ? s : 1f;
        }

        public void ApplyDpi() { ApplyDpi(false); }
        public void ApplyDpi(bool force) {
            float s = ScreenScale() * NotchView.UserScale;   // размер шторки из настроек — множитель к DPI
            if (!force && Math.Abs(View.Theme.Scale - s) < 0.001f && View.Theme.Dark == !NotchView.Light) return;
            Theme t = Theme.Create(!NotchView.Light);
            t.Scale = s;
            View.ApplyTheme(t);
        }

        int topTicks;
        public int Raised;   // сколько раз поднимали наверх (для проверки)
        public void RaiseToTop() {
            if (!IsHandleCreated || !Visible) return;
            if (Native.KeepOnTop(Handle, ShapeOnScreen())) Raised++;
        }

        public event EventHandler Collapsed;
        void RaiseCollapse() { EventHandler h = Collapsed; if (h != null) h(this, EventArgs.Empty); }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000 | 0x00080000; return cp; }   // WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED
        }

        LayeredSurface surface;
        Rectangle dirty;
        bool presentPending;
        public LayeredSurface Surface { get { return surface; } }
        public double PresentMaxMs, PresentSumMs; public int PresentCount;   // замер
        public double PaintSum, MaskSum, ComposeSum, PushSum;

        // Перерисовать изменившееся и отдать окну: содержимое и сглаженная форма → попиксельная альфа.
        public void Present() {
            presentPending = false;
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return;
            // Present вызывается из BeginInvoke и шага анимации: сбой GDI+ (LockBits, нехватка памяти) здесь
            // не должен уходить в цикл сообщений. Следующая перерисовка — заново на всё окно.
            try { PresentCore(); }
            catch (Exception e) { NotchHost.Report(e); dirty = new Rectangle(0, 0, Width, Height); }
        }

        void PresentCore() {
            System.Diagnostics.Stopwatch pw = System.Diagnostics.Stopwatch.StartNew();
            if (surface == null) surface = new LayeredSurface();
            Rectangle d = dirty; dirty = Rectangle.Empty;
            if (surface.Width != Width || surface.Height != Height) { surface.Ensure(Width, Height); d = new Rectangle(0, 0, Width, Height); }
            d.Intersect(new Rectangle(0, 0, Width, Height));
            if (d.Width <= 0 || d.Height <= 0) return;
            using (Graphics g = surface.ContentGraphics()) {
                g.SetClip(d);
                View.PaintInto(g, d);
            }
            double tPaint = pw.Elapsed.TotalMilliseconds;
            using (Graphics m = Graphics.FromImage(surface.Mask)) {
                m.SetClip(d);
                m.CompositingMode = CompositingMode.SourceCopy;
                m.Clear(Color.Transparent);
                m.CompositingMode = CompositingMode.SourceOver;
                m.SmoothingMode = SmoothingMode.AntiAlias;
                m.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (GraphicsPath p = NotchView.ShapePath(View.ShapeRect, View.CornerRadius))
                using (SolidBrush wb = new SolidBrush(Color.White)) m.FillPath(wb, p);
            }
            double tMask = pw.Elapsed.TotalMilliseconds;
            surface.Compose(d);
            double tCompose = pw.Elapsed.TotalMilliseconds;
            surface.Push(Handle, Location);
            double ms = pw.Elapsed.TotalMilliseconds; PresentSumMs += ms; PresentCount++; if (ms > PresentMaxMs) PresentMaxMs = ms;
            PaintSum += tPaint; MaskSum += tMask - tPaint; ComposeSum += tCompose - tMask; PushSum += ms - tCompose;
        }

        // Свёрнутая полоска; с загрузкой ПК посередине — шире.
        // «Выдох» — шире, по длине строки; главный маскот вырос (долго ждёт вас) — выше.
        public Size CollapsedSizeNow() { return CollapsedSize(); }
        Size CollapsedSize() {
            Theme t = View.Theme;
            int w = t.S(View.ShowStats || View.HasAsk ? 400 : 240), h = t.S(View.Grown ? 48 : 38);
            if (View.PeekActive) w = Math.Max(w, View.PeekWidth);
            int qw = View.QuickWidth;   // кнопки решения у маскота
            if (qw > 0) w = Math.Max(w, t.S(16 + 39 + 12 + 16 + 60) + qw);
            return new Size(Math.Min(w, Math.Max(t.S(240), ScreenBounds.Width - t.S(40))), h);
        }

        // Размер по состоянию: свёрнута — полоска; «Главная» и «Ответ» — панель; остальные страницы — выше (до 600).
        public Size SizeFor() {
            Theme t = View.Theme;
            if (!View.Expanded) return CollapsedSize();
            if (View.Page == "home") {
                // Главная растёт под список сеансов справа (все группы видны), но не выше 600 и экрана.
                int top0 = t.S(10) + t.S(34) + t.S(12) + t.S(14);
                int hh = Math.Max(t.S(232), Math.Min(top0 + View.HomeListHeight(), t.S(600)));
                return new Size(ExpandedWidth("home"), Math.Min(hh, ScreenBounds.Height - t.S(40)));
            }
            int W = ExpandedWidth(View.Page), rw = View.SplitRightWidth(W);   // страницы — в правой части
            int top = t.S(10) + t.S(34) + t.S(12) + t.S(14);
            int content = View.Page == "answer" ? View.AnswerContentHeight(rw) : View.ContentHeight(View.Page, rw);
            int h = Math.Max(t.S(View.Page == "answer" ? 232 : 320), Math.Min(top + content, t.S(600)));
            return new Size(W, Math.Min(h, ScreenBounds.Height - t.S(40)));
        }

        // Ширина раскрытой шторки — одна для всех страниц (900: настройкам нужны две колонки с подписями): при смене
        // страницы меняется только высота, кнопки не съезжают. На узком мониторе — не шире экрана.
        int ExpandedWidth(string page) {
            Theme t = View.Theme;
            int w = t.S(1080);   // карточка сеанса слева + страница справа
            if (ScreenBounds.Width > 0) w = Math.Min(w, Math.Max(t.S(760), ScreenBounds.Width - t.S(40)));
            return w;
        }

        public Rectangle ShapeOnScreen() {
            RectangleF s = View.ShapeRect;
            return new Rectangle(Left + (int)s.X, Top + (int)s.Y, (int)Math.Ceiling(s.Width), (int)Math.Ceiling(s.Height));
        }

        public void SetExpanded(bool expanded, string page) { SetExpanded(expanded, page, true); }

        // keyboard = false — раскрыть, не забирая клавиатуру у текущего окна (сценка обновления раскрывается сама).
        public void SetExpanded(bool expanded, string page, bool keyboard) {
            bool changed = View.Expanded != expanded;
            if (changed && expanded) View.PickNeeded();   // слева — тот, кто ждёт вас
            if (changed) View.CalmForMorph(expanded);   // раскрытие — маскоты рады вас видеть; без подскоков и наклонов
            View.Expanded = expanded;
            // Раскрыта — точный таймер (1 мс): кадры по 16 мс ровно, а не 15,6 / 31 вперемешку.
            if (expanded != preciseHeld) { preciseHeld = expanded; Native.TimerPrecise(expanded); }
            if (expanded) { expandedAt = DateTime.UtcNow; if (!string.IsNullOrEmpty(page)) View.Page = page; }
            Size s = SizeFor();
            Theme t = View.Theme;
            View.LayoutCollapsed = CollapsedSize();
            if (expanded) View.LayoutExpanded = s;
            if (changed && Visible && Motion.Enabled) View.Morphing = true;
            if (expanded) RaiseToTop();
            // Клавиатура: раскрыли — шторка принимает клавиши; свернули — фокус прежнему окну.
            if (expanded && changed && keyboard) TakeKeyboard();
            if (expanded && changed) View.MarkPageShown(true);   // раскрыли: строки каскадом, лимиты наполняются
            if (!expanded) {
                ReleaseKeyboard(); View.EndTyping();
                if (View.UpdPhase == "done" || View.UpdPhase == "error") View.UpdPhase = "";   // сценка обновления досмотрена
            }
            SetTargetSize(s, true);
            View.Invalidate();
        }

        // Страницу перерисовали (новые строки) — высота могла поменяться.
        public void Refit() { if (View.Expanded && View.Page != "home") SetTargetSize(SizeFor(), true); }

        // Окно: на месте по позиции (слева / по центру / справа), у верхнего края экрана. Меняется только в начале
        // и в конце анимации — не на каждом кадре.
        void ApplyWindow(int w, int h) {
            int x = ScreenBounds.X + (ScreenBounds.Width - w) / 2;
            if (Position == "left") x = ScreenBounds.X + Margin2;
            else if (Position == "right") x = ScreenBounds.Right - w - Margin2;
            Rectangle nb = new Rectangle(x, ScreenBounds.Y, w, h);
            if (Bounds != nb) { Bounds = nb; dirty = new Rectangle(0, 0, w, h); if (Visible) Present(); }
            if (Region != null) { Region old = Region; Region = null; old.Dispose(); }
        }

        // Фигура внутри окна — по ширине привязана к той же стороне, что и окно.
        void ApplyShape(float w, float h) {
            float x = (ClientSize.Width - w) / 2f;
            if (Position == "left") x = 0;
            else if (Position == "right") x = ClientSize.Width - w;
            View.Shape = new RectangleF(x, 0, w, h);
            // Радиус углов плавно меняется вместе с высотой: полоска — почти капсула, панель — мягкий угол.
            Theme t = View.Theme;
            Size le = View.LayoutExpanded;
            float h0 = t.S(38), h1 = Math.Max(h0 + 1, le.Height > 0 ? le.Height : t.S(232));
            float k = Math.Max(0f, Math.Min(1f, (h - h0) / (h1 - h0)));
            View.Progress = k;
            float rc = h0 * 0.45f, re = Math.Min(h * 0.12f + 6, 28);
            View.Corner = rc + (re - rc) * k;
        }

        // Окно всегда одного размера — с самую большую шторку (+ запас на перелёт пружины): окно не меняет размер
        // ни во время, ни в конце анимации (это и давало рывки и «призраки»). Всё вне фигуры прозрачно.
        Size WindowSize() {
            Theme t = View.Theme;
            int extra = t.S(16);
            int w = Math.Max(ExpandedWidth("settings"), t.S(760)) + extra * 2, h = Math.Min(t.S(600), ScreenBounds.Height - t.S(40)) + extra;
            return new Size(Math.Min(w, ScreenBounds.Width), Math.Min(h, ScreenBounds.Height));
        }

        public void SetTargetSize(Size s, bool animate) {
            target = s;
            if (View.Expanded) View.LayoutExpanded = s;
            Size ws = WindowSize();
            ApplyWindow(ws.Width, ws.Height);
            if (!animate || !Motion.Enabled || !Visible) {
                sw[0] = s.Width; sw[1] = 0; sh[0] = s.Height; sh[1] = 0;
                StopSpring();
                return;
            }
            if (sw[0] <= 0) { RectangleF cur = View.ShapeRect; sw[0] = cur.Width; sh[0] = cur.Height; }
            ApplyShape(sw[0], sh[0]);
            View.Invalidate();
            if (!running) {
                clock.Restart(); leftover = 0;
                Frames = 0; MaxGapMs = 0; gapClock.Restart();
                running = true;
                StartVsync();
            }
        }

        // Замер плавности последней анимации: кадров и самая долгая пауза между ними.
        public int Frames; public double MaxGapMs;
        readonly System.Diagnostics.Stopwatch gapClock = new System.Diagnostics.Stopwatch();

        double leftover;
        void Step() {
            // Пружина по реальному времени шагами по 1 мс, остаток копится — без дрожания от округления.
            double ms = clock.Elapsed.TotalMilliseconds; clock.Restart();
            leftover = Math.Min(leftover + ms, 120);
            bool a = false, b = false;
            while (leftover >= 1) {
                leftover -= 1;
                a = CardList.SpringStep(sw, target.Width, 0.001f); b = CardList.SpringStep(sh, target.Height, 0.001f);
                if (a && b) break;
            }
            double gap = gapClock.Elapsed.TotalMilliseconds; gapClock.Restart();
            if (Frames > 0 && gap > MaxGapMs) MaxGapMs = gap;
            Frames++;
            if (a && b) { StopSpring(); return; }
            RectangleF before = View.ShapeRect;
            ApplyShape(Math.Max(1f, sw[0]), Math.Max(1f, sh[0]));
            // Перерисовать только то, где фигура была и стала (остальное окно — прозрачное и не меняется).
            View.Invalidate(Rectangle.Inflate(Rectangle.Round(RectangleF.Union(before, View.ShapeRect)), 2, 2));
            Present();   // нарисовать и отдать окну сейчас, не дожидаясь очереди сообщений
        }

        // Кадры анимации — по обновлению экрана: поток ждёт следующий кадр монитора (DwmFlush) и сразу просит
        // поток шторки сделать шаг и нарисовать. Таймер WinForms для этого плох: его сообщения самые
        // низкоприоритетные и копятся за отрисовкой — отсюда паузы по 20–30 мс.
        void StartVsync() {
            // Поколение вместо проверки IsAlive: старый поток мог как раз выходить (running был false) и уже не
            // увидеть новый running = true — тогда кадров не было бы вовсе. Новый поток стартует всегда,
            // старый замечает смену поколения и завершается сам.
            int gen = System.Threading.Interlocked.Increment(ref vsyncGen);
            vsync = new System.Threading.Thread(delegate () {
                int fails = 0;
                while (running && gen == VsyncGen) {
                    if (Native.WaitVBlank() != 0) { fails++; System.Threading.Thread.Sleep(7); }
                    if (!running || gen != VsyncGen) break;
                    try {
                        if (IsDisposed || !IsHandleCreated) break;
                        Invoke((MethodInvoker)delegate { if (running && gen == VsyncGen) Step(); });
                    } catch {
                        // Сбой шага: снять running/Morphing, иначе SetTargetSize больше не запустит пружину и шторка застынет.
                        try { if (!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)delegate { try { StopSpring(); } catch { running = false; } }); else running = false; } catch { running = false; }
                        break;
                    }
                    if (fails > 30) {   // композиция выключена — вернуться к таймеру
                        try { BeginInvoke((MethodInvoker)delegate { if (running) { Native.TimerPrecise(true); spring.Start(); } }); } catch { }
                        break;
                    }
                }
            });
            vsync.IsBackground = true;
            vsync.Name = "Notch vsync";
            vsync.Start();
        }

        void StopSpring() {
            running = false;
            if (spring.Enabled) { spring.Stop(); Native.TimerPrecise(false); }
            View.Morphing = false;
            RectangleF before = View.ShapeRect;
            ApplyShape(target.Width, target.Height);
            View.Corner = -1; View.Progress = View.Expanded ? 1 : 0;
            View.Invalidate(Rectangle.Inflate(Rectangle.Round(RectangleF.Union(before, View.ShapeRect)), 2, 2));
        }

        bool preciseHeld;
        protected override void Dispose(bool disposing) { running = false; if (disposing) { if (spring.Enabled) Native.TimerPrecise(false); if (preciseHeld) { preciseHeld = false; Native.TimerPrecise(false); } spring.Dispose(); outside.Dispose(); if (surface != null) surface.Dispose(); } base.Dispose(disposing); }
    }

    // Поток шторки: своё окно и свой цикл сообщений. Все вызовы из трея — через Post (BeginInvoke) в поток шторки;
    // щелчки шторки — в очередь Commands.
    public static class NotchHost {
        static System.Threading.Thread thread;
        static NotchForm form;
        static Microsoft.Win32.SessionSwitchEventHandler onSession;
        static Microsoft.Win32.PowerModeChangedEventHandler onPower;
        public static readonly System.Collections.Concurrent.ConcurrentQueue<NotchEventArgs> Commands = new System.Collections.Concurrent.ConcurrentQueue<NotchEventArgs>();
        // Последняя ошибка в потоке шторки (поток при этом продолжает работать) — для лога трея и проверок.
        public static string LastError;
        public static string LastStack;    // полный текст последнего сбоя (со стеком) — для «Скопировать отчёт»
        public static int ErrorCount;
        static readonly object errorLock = new object();   // ошибка и её стек — вместе, сброс из трея — не вперемешку с записью
        public static void ResetErrors() { lock (errorLock) { LastError = null; LastStack = null; ErrorCount = 0; } }

        public static bool Running { get { NotchForm f = form; return f != null && !f.IsDisposed && f.IsHandleCreated; } }
        public static NotchForm Form { get { return form; } }

        internal static void Report(Exception e) {
            if (e == null) return;
            string full = e.ToString();
            lock (errorLock) {
                LastError = DateTime.UtcNow.ToString("o") + " " + e.GetType().Name + ": " + e.Message;
                LastStack = full.Length > 3000 ? full.Substring(0, 3000) : full;
                ErrorCount++;
            }
        }

        // Будильник трея: щелчок в шторке будит поток трея сразу (а не на его следующем такте до 100 мс).
        public static TrayWaker Waker;
        static void WakeTray() { TrayWaker w = Waker; if (w != null) w.Wake(); }
        // Разбудить трей сейчас (пришёл хук, событие по каналу или запрос из сети), не дожидаясь его таймера.
        public static void Wake() { WakeTray(); }

        public static void Start() {
            if (Running) return;
            System.Threading.ManualResetEvent ready = new System.Threading.ManualResetEvent(false);
            thread = new System.Threading.Thread(delegate () {
                // Исключение в обработчике окна (таймер, отрисовка) не должно убивать поток шторки:
                // цикл сообщений ловит его, запоминает и продолжает работу.
                try { Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException, false); } catch { }
                Application.ThreadException += delegate (object s, System.Threading.ThreadExceptionEventArgs e) { Report(e.Exception); };
                NotchForm f = new NotchForm();
                f.View.Command += delegate (object s, NotchEventArgs e) { Commands.Enqueue(e); WakeTray(); };
                f.Collapsed += delegate { Commands.Enqueue(new NotchEventArgs("collapse", "", null, Point.Empty)); WakeTray(); };
                IntPtr h = f.Handle;   // создать окно в этом потоке
                form = f;
                // Заблокирован экран или компьютер засыпает — анимация на паузе (не тратим процессор впустую).
                try {
                    onSession = delegate (object s, Microsoft.Win32.SessionSwitchEventArgs e) {
                        Microsoft.Win32.SessionSwitchReason k = e.Reason;
                        if (k == Microsoft.Win32.SessionSwitchReason.SessionLock || k == Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect || k == Microsoft.Win32.SessionSwitchReason.RemoteDisconnect) NotchView.Paused = true;
                        else if (k == Microsoft.Win32.SessionSwitchReason.SessionUnlock || k == Microsoft.Win32.SessionSwitchReason.ConsoleConnect || k == Microsoft.Win32.SessionSwitchReason.RemoteConnect) NotchView.Paused = false;
                    };
                    onPower = delegate (object s, Microsoft.Win32.PowerModeChangedEventArgs e) {
                        if (e.Mode == Microsoft.Win32.PowerModes.Suspend) NotchView.Paused = true;
                        else if (e.Mode == Microsoft.Win32.PowerModes.Resume) NotchView.Paused = false;
                    };
                    Microsoft.Win32.SystemEvents.SessionSwitch += onSession;
                    Microsoft.Win32.SystemEvents.PowerModeChanged += onPower;
                } catch { }
                ready.Set();
                Application.Run(new ApplicationContext());
                try { f.Dispose(); } catch { }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.IsBackground = true;
            thread.Name = "Notch";
            thread.Start();
            ready.WaitOne(10000);
        }

        // В поток шторки. Делегат получает ту форму, что была при вызове, а не статическое поле:
        // Stop мог обнулить поле, пока вызов ждал в очереди.
        public static void Post(Action<NotchForm> a) {
            NotchForm f = form;
            if (f == null || f.IsDisposed || !f.IsHandleCreated) return;
            try { f.BeginInvoke((MethodInvoker)delegate { if (f.IsDisposed) return; try { a(f); } catch (Exception e) { Report(e); } }); } catch { }
        }

        // Синхронный вызов в потоке шторки (для тестов и чтения состояния).
        public static T Call<T>(Func<NotchForm, T> fn) {
            NotchForm f = form;
            if (f == null || f.IsDisposed || !f.IsHandleCreated) return default(T);
            try { return (T)f.Invoke((Func<T>)delegate { return fn(f); }); } catch (Exception e) { Report(e); return default(T); }
        }

        public static void Place(Rectangle screen, string position, int margin) {
            Post(delegate (NotchForm f) {
                f.ScreenBounds = screen; f.Position = position; f.Margin2 = margin;
                f.ApplyDpi();
                f.SetTargetSize(f.SizeFor(), false);
                if (!f.Visible) f.Show();
            });
        }

        public static void SetItems(NotchItem[] items) { Post(delegate (NotchForm f) { f.View.SetItems(items); }); }
        // Привлекать внимание (настройка «Привлекать внимание»): «выдох», свечение, зов, рост, бегущая строка, сводка.
        public static void SetAttention(bool on) {
            Post(delegate (NotchForm f) {
                if (f.View.Attention == on) return;
                f.View.Attention = on;
                f.SetExpanded(f.View.Expanded, null);
                f.View.Invalidate();
            });
        }
        // Загрузка ПК посередине свёрнутой шторки (настройка «Загрузка ПК»): ширина свёрнутой меняется пружиной.
        public static void SetShowStats(bool show) {
            Post(delegate (NotchForm f) {
                if (f.View.ShowStats == show) return;
                f.View.ShowStats = show;
                f.View.UpdateTimer();   // замер идёт из таймера шторки — запустить, даже если сеансов нет
                f.SetExpanded(f.View.Expanded, null);
            });
        }
        public static void SetRows(string page, NotchRow[] rows) { Post(delegate (NotchForm f) { f.View.SetRows(page, rows); f.Refit(); }); }
        public static void SetAnswer(string id, string text) { Post(delegate (NotchForm f) { f.View.SetAnswer(id, text); f.Refit(); }); }
        public static void SetLimits(float left5, string detail5, float leftWeek, string detailWeek, bool stale, bool soundOff) {
            Post(delegate (NotchForm f) {
                NotchView v = f.View;
                v.Left5 = left5; v.Detail5 = detail5 ?? ""; v.LeftWeek = leftWeek; v.DetailWeek = detailWeek ?? "";
                v.LimitsStale = stale; v.SoundOff = soundOff; v.Invalidate();
            });
        }
        // Открыть сеанс на главной раскрытой шторки (щелчок по событию в истории).
        public static void Select(string id) { Post(delegate (NotchForm f) { f.View.SelectedId = id; f.View.Picked(); f.View.SetPage("home"); f.View.Invalidate(); }); }
        // Тема (светлая/тёмная) и размер шторки — сразу, с пересчётом раскладки.
        public static void SetLook(bool light, float scale) {
            Post(delegate (NotchForm f) {
                if (NotchView.Light == light && Math.Abs(NotchView.UserScale - scale) < 0.001f) return;
                NotchView.Light = light; NotchView.UserScale = scale;
                f.ApplyDpi(true);
                f.View.LayoutCollapsed = f.CollapsedSizeNow();
                f.SetTargetSize(f.SizeFor(), false);
                f.View.Invalidate();
            });
        }
        public static void ShowQuick(string id) { Post(delegate (NotchForm f) { f.View.ShowQuick(id); }); }
        public static void Peek(string text, int ms) { Post(delegate (NotchForm f) { if (!f.View.Expanded) f.View.StartPeek(text, null, ms); }); }
        // Сообщение: в раскрытой шторке — плашкой внизу, в свёрнутой — «выдохом».
        public static void SetUpdate(bool on) { Post(delegate (NotchForm f) { if (f.View.UpdateAvailable != on) { f.View.UpdateAvailable = on; f.View.Invalidate(); } }); }
        public static void Notice(string text, int ms) { Post(delegate (NotchForm f) { if (f.View.Expanded) f.View.Notice(text, ms); else f.View.StartPeek(text, null, ms); }); }
        public static void SetExpanded(bool expanded, string page) { Post(delegate (NotchForm f) { f.SetExpanded(expanded, page); }); }
        // Обновление: ход — в сценке на странице «Обновление»; ShowUpdate ещё и раскрывает шторку на ней (без клавиатуры).
        public static void SetUpdateProgress(string phase, double pct, string detail) {
            Post(delegate (NotchForm f) { f.View.SetUpdateProgress(phase, pct, detail); f.Refit(); });
        }
        // Раскрыть шторку на странице (без клавиатуры) или перейти на неё, если уже раскрыта.
        public static void ShowPage(string page) {
            Post(delegate (NotchForm f) {
                if (!f.View.Expanded) f.SetExpanded(true, page, false);
                else { f.View.SetPage(page); f.Refit(); }
            });
        }
        public static void ShowUpdate(string phase, double pct, string detail) {
            Post(delegate (NotchForm f) {
                f.View.SetUpdateProgress(phase, pct, detail);
                if (!f.View.Expanded) f.SetExpanded(true, "update", false);
                else { f.View.SetPage("update"); f.Refit(); }
            });
        }
        public static void Toggle(string page) { Post(delegate (NotchForm f) { f.SetExpanded(!f.View.Expanded, page); }); }
        public static void SetHold(bool hold) { Post(delegate (NotchForm f) { f.Hold = hold; }); }
        public static bool Expanded { get { return Running && Call<bool>(delegate (NotchForm f) { return f.View.Expanded; }); } }
        public static string Page { get { return Running ? Call<string>(delegate (NotchForm f) { return f.View.Page; }) : ""; } }
        public static string AnswerOf(string id) { return Running ? Call<string>(delegate (NotchForm f) { return f.View.Answer(id); }) : null; }
        public static bool IsExpanded() { return Running && Call<bool>(delegate (NotchForm f) { return f.View.Expanded; }); }
        // Без ожидания потока шторки (для частого опроса из таймера трея): раскрыта ли сейчас.
        public static bool ExpandedNow { get { NotchForm f = form; return f != null && !f.IsDisposed && f.View.Expanded; } }
        public static int ItemCount { get { return Running ? Call<int>(delegate (NotchForm f) { return f.View.Count; }) : 0; } }
        public static int RowCount(string page) { return Running ? Call<int>(delegate (NotchForm f) { return f.View.Rows(page).Length; }) : 0; }
        // Щелчок по области шторки в её потоке (для тестов).
        public static void ClickArea(string hit) { if (Running) Call<bool>(delegate (NotchForm f) { f.View.ClickArea(hit, Point.Empty); return true; }); }

        public static void Stop() {
            NotchForm f = form;
            if (f != null && !f.IsDisposed && f.IsHandleCreated) {
                try { f.BeginInvoke(new Action(delegate { f.Close(); Application.ExitThread(); })); } catch { }
            }
            if (thread != null) thread.Join(3000);
            // Обработчики SystemEvents статические: без отписки каждый Start/Stop добавлял бы ещё пару.
            try { if (onSession != null) Microsoft.Win32.SystemEvents.SessionSwitch -= onSession; } catch { }
            try { if (onPower != null) Microsoft.Win32.SystemEvents.PowerModeChanged -= onPower; } catch { }
            onSession = null; onPower = null;
            form = null; thread = null;
        }
    }
}
