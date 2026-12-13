// claude-notifier: набор звуков «Маскот» для уведомлений — синтезируется в памяти (WAV 22 кГц, моно); трей
// пишет его в DataRoot\sounds (Install-NotifierMascotSounds).
using System;
using System.IO;

namespace ClaudeNotifier.Ui {
    public static class MascotSound {
        const int Rate = 22050;

        // Набор «Маскот» для уведомлений: колокольчики (основной тон + неровные обертоны с затуханием).
        // done — две ноты вверх; permission — три ноты, зовёт; error — две вниз, минор; limit — низкий двойной.
        public static byte[] EventWave(string type) {
            double[][] notes;   // { частота, начало (с), длительность (с) }
            switch (type) {
                case "permission": notes = new double[][] { new double[] { 784, 0, 0.5 }, new double[] { 988, 0.12, 0.5 }, new double[] { 1175, 0.24, 0.7 } }; break;
                case "error": notes = new double[][] { new double[] { 659, 0, 0.5 }, new double[] { 523, 0.16, 0.8 } }; break;
                case "limit": notes = new double[][] { new double[] { 392, 0, 0.35 }, new double[] { 392, 0.22, 0.5 } }; break;
                default: notes = new double[][] { new double[] { 1047, 0, 0.6 }, new double[] { 1568, 0.13, 0.9 } }; break;
            }
            double total = 0;
            foreach (double[] nn in notes) total = Math.Max(total, nn[1] + nn[2]);
            int n = (int)((total + 0.05) * Rate);
            float[] s = new float[n];
            foreach (double[] nn in notes) {
                int start = (int)(nn[1] * Rate), len = (int)(nn[2] * Rate);
                for (int i = 0; i < len && start + i < n; i++) {
                    double t = (double)i / Rate;
                    double env = Math.Min(1, t / 0.004) * Math.Exp(-t * 6.5);
                    double v = Math.Sin(2 * Math.PI * nn[0] * t) + 0.35 * Math.Sin(2 * Math.PI * nn[0] * 2.76 * t) * Math.Exp(-t * 9) + 0.15 * Math.Sin(2 * Math.PI * nn[0] * 5.4 * t) * Math.Exp(-t * 14);
                    s[start + i] += (float)(v * env * 0.22);
                }
            }
            return ToWav(s);
        }

        static byte[] ToWav(float[] s) {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms)) {
                int data = s.Length * 2;
                w.Write(new char[] { 'R', 'I', 'F', 'F' }); w.Write(36 + data);
                w.Write(new char[] { 'W', 'A', 'V', 'E' });
                w.Write(new char[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(new char[] { 'd', 'a', 't', 'a' }); w.Write(data);
                foreach (float v in s) w.Write((short)Math.Max(-32767, Math.Min(32767, (int)(v * 32767))));
                w.Flush();
                return ms.ToArray();
            }
        }
    }
}
