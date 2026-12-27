# Halo

Right-click any file and convert it from a ring that opens around it.

![Halo](docs/halo.png)

## Install

Open PowerShell and paste:

```powershell
irm https://raw.githubusercontent.com/x28k/Halo/main/install.ps1 | iex
```

No administrator rights needed. Halo is built on your PC with the compiler that ships inside Windows, so there is no exe to download.

## Use

1. Right-click a file or folder, choose **Show more options**, then **Halo**. Shift + right-click opens that menu directly.
2. Pick a format. The new file is saved beside the original, and the original is never changed.
3. **Undo** sends the new file to the Recycle Bin. The gear changes the color and language.

| Type | Convert to |
|---|---|
| Images | PNG, JPG, WEBP, GIF, BMP, ICO, PDF |
| Video | MP4, MKV, MOV, WEBM, AVI, GIF, MP3 |
| Audio | MP3, WAV, FLAC, M4A, OGG, OPUS |
| Files, folders, archives | ZIP, RAR, 7Z, TAR, extract |

- Select several files to convert them together.
- **Smaller** reduces the size of images and videos.
- Video, audio and WEBP need [FFmpeg](https://ffmpeg.org) (free). The installer offers to add it.
- Creating RAR needs [WinRAR](https://www.win-rar.com). Without it, use ZIP, 7Z or TAR.

Made for Windows 11.

## Uninstall

```powershell
irm https://raw.githubusercontent.com/x28k/Halo/main/uninstall.ps1 | iex
```

Or remove it from the installed apps list in Windows Settings.

---

<div dir="rtl">

## بالعربي

كلك يمين على أي ملف، وحوّله من دائرة تفتح حوله.

**التثبيت:** افتح PowerShell والصق أمر التثبيت الموجود فوق. لا يحتاج صلاحيات مسؤول، ويُبنى البرنامج على جهازك بالمترجم الموجود في ويندوز.

**الاستخدام:**

1. كلك يمين على ملف أو مجلد، ثم Show more options، ثم Halo. ومع زر Shift تفتح هذه القائمة مباشرة.
2. اختر الصيغة. يُحفظ الملف الجديد بجانب الأصل، والأصل لا يتغير أبدًا.
3. زر «تراجع» ينقل الملف الجديد إلى سلة المحذوفات، ومن الترس تغيّر اللون واللغة.

**ملاحظات:**

- حدّد عدة ملفات لتحويلها معًا، واستخدم «تصغير» لتقليل حجم الصور والفيديو.
- الفيديو والصوت وصيغة WEBP تحتاج برنامج FFmpeg المجاني، والمثبّت يعرض إضافته.
- إنشاء ملفات RAR يحتاج WinRAR، وبدونه استخدم ZIP أو 7Z أو TAR.

**الحذف:** الصق أمر الحذف الموجود فوق، أو احذفه من قائمة التطبيقات في إعدادات ويندوز.

</div>
