// claude-notifier: маскот шторки — один на все сеансы, Claude (ClaudeMascot.cs), у каждого сеанса свой цвет.
// Здесь — настроение маскота от шторки (CatMood) и рисование с движением всей фигуры (MascotMotion).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ClaudeNotifier.Ui {
    // Настроение маскота от шторки: «Ага!» (сколько секунд назад Claude сделал действие), глубокая задумчивость
    // (долго без действий), сколько агентов работает, куда смотреть (курсор рядом), машет, зовёт вас.
    public sealed class CatMood {
        public float AhaAge = -1f;
        public bool Deep;
        public int Agents;
        public bool HasLook;
        public float LookX, LookY;
        public float LookW = 1f;          // 0..1 — насколько маскот сейчас смотрит на курсор (плавно растёт и спадает)
        public float Wave;                // 0..1: машет ручкой
        // Движение всей фигуры (шторка считает пружинами): сжатие/растяжение по вертикали (1 — как есть; объём
        // сохраняется — по горизонтали 1/√), запаздывание верха (сдвиг верха вбок в долях высоты), подъём (доли высоты),
        // наклон (градусы) — вокруг точки опоры внизу.
        public float SquashY = 1f, Shear, Lift, Lean;
        public string EyesOverride;       // мимика сценок (потягивается, чешет ухо, дремлет)
        public bool Asks;                 // закончил и спрашивает вас — маскот Claude зовёт («?» над головой)
        public bool HasMotion { get { return Math.Abs(SquashY - 1f) > 0.002f || Math.Abs(Shear) > 0.002f || Math.Abs(Lift) > 0.001f || Math.Abs(Lean) > 0.05f; } }
    }

    public static class Mascot {
        // Маскот Claude в статусе state; движение фигуры (пружины шторки) — из mood.
        public static void Paint(Graphics g, RectangleF r, string state, float t, int seed, bool animate, CatMood mood) {
            GraphicsState cs = null;
            if (mood != null && mood.HasMotion) { cs = g.Save(); MascotMotion.Apply(g, r, mood.SquashY, mood.Shear, mood.Lift, mood.Lean); }
            try { ClaudeMascot.Paint(g, r, state, t, seed, animate, mood); }
            finally { if (cs != null) g.Restore(cs); }
        }
    }

    // Сравнение кадров (тесты): сколько пикселей отличаются больше чем на threshold в любом канале.
    public static class PixelDiff {
        public static int Count(byte[] a, byte[] b, int threshold) {
            int n = Math.Min(a.Length, b.Length), bad = 0;
            for (int i = 0; i + 3 < n; i += 4) {
                int d = Math.Max(Math.Abs(a[i] - b[i]), Math.Max(Math.Abs(a[i + 1] - b[i + 1]), Math.Abs(a[i + 2] - b[i + 2])));
                if (d > threshold) bad++;
            }
            return bad;
        }
    }
}
