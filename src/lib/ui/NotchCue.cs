// claude-notifier: главный маскот (карточка сеанса слева) откликается на всё, что вы делаете в шторке.
//  • Открыли пункт меню — с любопытством поворачивается к правой части, брови вверх, чуть кивает.
//  • Раздел настроек — кивает и смотрит туда же; включили тумблер — кивок и галочка; выключили — жмурится
//    и поджимает губы; раскрыли список — заглядывает в него.
//  • Прокрутили — глаза бегут за прокруткой вверх или вниз.
//  • Выключили звук — зажмуривается и пригибается («тсс»); включили — радостно подпрыгивает.
//  • Другой сеанс сменил статус — оглядывается на него.
//  • «Устройства» — машет; «Ответ» — читает текст справа, водя глазами по строкам; «Статистика» с лимитом
//    на исходе — время от времени нервничает; на остальных страницах, пока курсор далеко, поглядывает направо.
// Каждая реакция — плавно нарастает и спадает (без щелчков); курсор рядом — главнее фонового взгляда.
// «Меньше движения» в Windows — ничего из этого.
using System;
using System.Drawing;

namespace ClaudeNotifier.Ui {
    public sealed partial class NotchView {
        string cueKind;
        DateTime cueAt = DateTime.MinValue;
        float cueDir;

        static double CueLength(string k) {
            switch (k) {
                case "page": case "notice": return 1.0;
                case "section": return 0.8;
                case "off": return 0.8;
                case "look": return 1.3;
                case "scroll": return 0.7;
                case "sound-off": return 1.1;
                case "sound-on": return 0.9;
                case "wave": return 1.8;
                default: return 0;
            }
        }

        bool CueActive { get { return cueKind != null && Since(cueAt) < CueLength(cueKind); } }

        // Реакция главного маскота. dir — для прокрутки: +1 вниз, −1 вверх.
        void Cue(string kind, float dir) {
            if (!Animate || kind == null) return;
            // Прокрутка колесом идёт сериями — продлеваем ту же реакцию, а не начинаем заново (иначе мигает).
            if (kind == "scroll" && cueKind == "scroll" && Since(cueAt) < CueLength("scroll")) { cueAt = DateTime.UtcNow.AddSeconds(-0.15); cueDir = dir; WakePlay(); return; }
            cueKind = kind; cueAt = DateTime.UtcNow; cueDir = dir;
            if (kind == "page" || kind == "notice") Bump(-0.6f);        // лёгкий кивок-«о!»
            else if (kind == "section") Bump(-0.9f);
            else if (kind == "sound-on") Bump(1.8f);                    // подпрыгнул
            else if (kind == "sound-off") Bump(-1.4f);                  // пригнулся
            WakePlay();
        }
        void Cue(string kind) { Cue(kind, 0f); }

        // Из UserMood (главный маскот): реакция на последнее действие и фоновое настроение страницы.
        void CueMood(CatMood md, RectangleF face) {
            if (!Animate) return;
            // --- Фон страницы (только раскрытая шторка) ---
            // Взгляд на курсор (его вес cw плавно растёт и спадает) смешивается с фоновым — глаза не перескакивают.
            float pw = Anim("cue:bg", Expanded && Page != "home" ? 1f : 0f, 7f);   // на главную — фон плавно уходит
            if (Expanded && pw > 0.01f) {
                float cw = md.HasLook ? Math.Max(0f, Math.Min(1f, md.LookW)) : 0f, bx, by;
                float ox = md.HasLook ? md.LookX : 0f, oy = md.HasLook ? md.LookY : 0f, ow = md.HasLook ? md.LookW : 0f;
                if (Page == "answer") {
                    // Читает ответ справа: глаза ползут по строке и плавно возвращаются к началу следующей.
                    double ph = (T * 0.45) % 1.0;
                    bx = ph < 0.82 ? 0.25f + 0.7f * MascotMotion.Smooth((float)(ph / 0.82)) : 0.95f - 0.7f * MascotMotion.Smooth((float)((ph - 0.82) / 0.18));
                    by = -0.3f + 0.08f * (float)Math.Sin(T * 0.45 * Math.PI * 0.5);
                } else { bx = 0.7f; by = 0.05f; }   // поглядывает на страницу
                float lx = Mix(bx, md.HasLook ? md.LookX : bx, cw), ly = Mix(by, md.HasLook ? md.LookY : by, cw), lw = Mix(0.75f, 1f, cw);
                md.LookX = Mix(ox, lx, pw); md.LookY = Mix(oy, ly, pw); md.LookW = Mix(ow, lw, pw); md.HasLook = true;
                if (Page == "stats" && Left5 >= 0 && Left5 <= 10 && md.React == null) {
                    double ph = T % 7.0;   // время от времени переживает за лимит
                    if (ph < 1.4) { md.React = "nervous"; md.ReactAge = (float)ph; }
                }
            }
            // --- Реакция на действие ---
            if (!CueActive) return;
            double a = Since(cueAt), len = CueLength(cueKind);
            float w = (float)Math.Max(0, Math.Min(1.0, Math.Min(a / 0.12, (len - a) / 0.28)));   // плавно входит и выходит
            float bell = (float)Math.Sin(Math.PI * Math.Min(1.0, a / len));
            switch (cueKind) {
                case "page": case "section": case "notice":
                    md.HasLook = true; md.LookX = Mix(md.LookX, 0.95f, w); md.LookY = Mix(md.LookY, cueKind == "notice" ? -0.1f : 0.1f, w); md.LookW = Math.Max(md.LookW, w);
                    md.Brow = Math.Max(md.Brow, 0.75f * bell);
                    if (cueKind == "page" && a < 0.35) md.EyesOverride = "wide";
                    md.Lean += 3f * w;   // подался к странице
                    break;
                case "off":
                    if (a < 0.65) { md.EyesOverride = "squint"; md.MouthOverride = "flat"; }
                    md.Lean -= 4f * w;   // отпрянул
                    break;
                case "look":
                    md.HasLook = true; md.LookX = Mix(md.LookX, 0.8f, w); md.LookY = Mix(md.LookY, -0.75f, w); md.LookW = Math.Max(md.LookW, w);
                    md.Brow = Math.Max(md.Brow, 0.5f * w);
                    md.Lean += 4f * w;
                    break;
                case "scroll":
                    md.HasLook = true; md.LookX = Mix(md.LookX, 0.75f, w); md.LookY = Mix(md.LookY, cueDir > 0 ? -0.85f : 0.75f, w); md.LookW = Math.Max(md.LookW, w);
                    break;
                case "sound-off":
                    if (a < 0.9) { md.EyesOverride = "closed"; md.MouthOverride = "flat"; }
                    md.SquashY *= 1f - 0.05f * w;
                    break;
                case "sound-on":
                    if (a < 0.7) md.EyesOverride = "happy";
                    md.Lift += 0.06f * (float)Math.Max(0, Math.Sin(Math.PI * Math.Min(1.0, a / 0.45)));
                    break;
                case "wave":
                    md.Wave = Math.Max(md.Wave, bell);
                    if (a > 0.2 && a < 1.5) md.EyesOverride = "smile";
                    break;
            }
        }

        static float Mix(float a, float b, float k) { return a + (b - a) * k; }
    }
}
