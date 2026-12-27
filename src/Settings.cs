using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Media;

namespace Halo
{
    public class Theme
    {
        public string Name;
        public Color Fill;  // the highlighted slice
        public Color Ink;   // text on Fill
        public Color Light; // accent text and progress on the dark ring

        static Color C(int rgb) { return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb); }

        public static readonly Theme[] All =
        {
            new Theme { Name = "Pink",  Fill = C(0xC2255C), Ink = Colors.White, Light = C(0xF783AC) },
            new Theme { Name = "Blue",  Fill = C(0x1971C2), Ink = Colors.White, Light = C(0x74C0FC) },
            new Theme { Name = "Green", Fill = C(0x5DCAA5), Ink = C(0x04342C),  Light = C(0x5DCAA5) },
            new Theme { Name = "Gray",  Fill = C(0xDEE2E6), Ink = C(0x212529),  Light = C(0xCED4DA) }
        };
    }

    /// <summary>Colour and language, kept in settings.ini beside Halo.exe.</summary>
    public static class Settings
    {
        static readonly string Store = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini");
        public static Theme Theme = Theme.All[0];
        public static bool Arabic = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";

        public static void Load()
        {
            try
            {
                if (!File.Exists(Store)) return;
                foreach (var line in File.ReadAllLines(Store))
                {
                    if (line == "language=ar") Arabic = true;
                    if (line == "language=en") Arabic = false;
                    if (line.StartsWith("color="))
                        Theme = Theme.All.FirstOrDefault(t => t.Name == line.Substring(6)) ?? Theme;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static void Save()
        {
            try { File.WriteAllLines(Store, new[] { "color=" + Theme.Name, "language=" + (Arabic ? "ar" : "en") }); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>English text is the key; anything without a translation is shown as it is.</summary>
    public static class Words
    {
        static readonly Dictionary<string, string> Ar = new Dictionary<string, string>
        {
            { "Smaller", "تصغير" },
            { "Extract", "فك الضغط" },
            { "Archive", "ضغط" },
            { "Back", "رجوع" },
            { "Settings", "الإعدادات" },
            { "Color and language", "اللون واللغة" },
            { "Pink", "وردي" },
            { "Blue", "أزرق" },
            { "Green", "أخضر" },
            { "Gray", "رمادي" },
            { "Choose a format", "اختر الصيغة" },
            { "{0} items", "العناصر: {0}" },
            { "To {0}", "تحويل إلى {0}" },
            { "Extracting", "جارٍ فك الضغط" },
            { "Shrinking", "جارٍ تصغير الحجم" },
            { "Click to cancel", "اضغط للإلغاء" },
            { "Saved", "تم الحفظ" },
            { "{0} saved", "تم الحفظ: {0}" },
            { "Click to show", "اضغط لعرض الملفات" },
            { "Nothing to do", "لا حاجة للتحويل" },
            { "Already that format", "الصيغة نفسها أصلًا" },
            { "Not converted", "لم يتم التحويل" },
            { "{0} failed", "فشل: {0}" },
            { "{0} saved, {1} failed", "نجح {0} وفشل {1}" },
            { "Undo", "تراجع" },
            { "Undone", "تم التراجع" },
            { "Moved to Recycle Bin", "نُقل إلى سلة المحذوفات" },
            { "Could not undo", "تعذّر التراجع" },
            { "File is empty", "الملف فارغ" },
            { "File is too large", "الملف كبير جدًا" },
            { "No permission to save here", "لا توجد صلاحية للحفظ هنا" },
            { "This type is not supported", "هذا النوع غير مدعوم" },
            { "Nothing was produced", "لم ينتج أي ملف" },
            { "Already as small as it gets", "الحجم صغير أصلًا" },
            { "FFmpeg is not installed", "برنامج FFmpeg غير مثبت" },
            { "Disk is full", "القرص ممتلئ" },
            { "File could not be converted", "تعذّر تحويل الملف" },
            { "File is damaged or not supported", "الملف تالف أو غير مدعوم" },
            { "This video has no sound", "المقطع بدون صوت" },
            { "No video in this file", "لا يوجد فيديو في الملف" },
            { "Picture is damaged or not supported", "الصورة تالفة أو غير مدعومة" },
            { "RAR needs WinRAR", "صيغة RAR تحتاج WinRAR" },
            { "Some files could not be read", "تعذّرت قراءة بعض الملفات" },
            { "Windows tar is missing", "أداة tar غير موجودة في ويندوز" },
            { "Archive is damaged or has a password", "الملف المضغوط تالف أو محمي بكلمة مرور" }
        };

        public static string T(string english)
        {
            string s;
            return Settings.Arabic && Ar.TryGetValue(english, out s) ? s : english;
        }

        public static string T(string english, params object[] values) { return string.Format(T(english), values); }
    }
}
