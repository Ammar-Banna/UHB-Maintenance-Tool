# UHB Maintenance Tool

أداة محمولة لتجهيز أجهزة جامعة حفر الباطن (الموظفين، اللابتوبات، المعامل): تثبّت البرامج، وتضبط النظام، وتتحقق من النتيجة، وتحفظ تقريرًا لكل جهاز. تعمل بالعربية والإنجليزية، من الفلاش مباشرة وبدون تثبيت.

A portable Windows app that prepares University of Hafr Al Batin devices. It installs software by group, applies settings, verifies the result and saves a report per device. Arabic and English.

![مراجعة المهام قبل البدء](docs/screenshots/ar-review.png)

| أثناء التنفيذ | النتيجة |
|---|---|
| ![](docs/screenshots/ar-running.png) | ![](docs/screenshots/ar-done.png) |

## الاستخدام

1. نزّل `UHB-Maintenance-Tool` من آخر تشغيل ناجح في صفحة **Actions**، وفك الضغط على الفلاش.
2. انسخ ملفات التثبيت إلى `data\setupFiles` بأسمائها السابقة نفسها. الأداة تعرض اسم أي ملف ناقص.
3. شغّل `UHB Maintenance Tool.exe`، واختر المجموعة. المهام الجاهزة تُحدَّد تلقائيًا ما عدا الحساسة، فراجعها ثم ابدأ.

| المجلد | محتواه |
|---|---|
| `data\setupFiles` | ملفات التثبيت |
| `data\bootLogo` | محتويات [HackBGRT](https://github.com/Metabolix/HackBGRT)، لشعار الإقلاع فقط |
| `data\catalog.json` | البرامج والمجموعات، ويُنشأ عند أول حفظ من «إدارة البرامج» |
| `data\settings.json` | اللغة وبصمة كلمة المرور |
| `data\reports` | تقارير الأجهزة |

**إضافة برنامج:** افتح «إدارة البرامج»، واختر ملف التثبيت، فتتعرف الأداة على نوعه وتعبّئ خيارات التثبيت الصامت. زر «جرّب التثبيت» يثبّته فعليًا على جهازك للتأكد، ويعبّئ مسار التحقق.

![إدارة البرامج](docs/screenshots/ar-editor.png)

**مسار التحقق:** اكتب مسار ملف تشغيل البرنامج، لا مجلده، لأن التثبيت المتعثر قد يترك المجلد. الرمز `*` يغني عن رقم الإصدار، مثل `%ProgramFiles%\R\R-*\bin\R.exe`.

**تجربة بلا مخاطر:** شغّل الأداة بالخيار `--demo`، فتحاكي كل شيء دون تغيير الجهاز.

**نسيت كلمة مرور الأداة؟** احذف `data\settings.json` وعيّن كلمة جديدة. هي تمنع التعديل بالخطأ، ولا تحمي ممن يستطيع تعديل ملفات الفلاش.

## Development

Requires the .NET 10 SDK. Core logic builds and tests on any system; the app runs on Windows 10/11 x64.

```
dotnet test tests/UhbTool.Core.Tests
dotnet run --project src/UhbTool.App -- --demo
dotnet publish src/UhbTool.App -c Release -o dist
```

| Path | Purpose |
|---|---|
| `src/UhbTool.Core` | Catalogue, run engine, disk planning, reports, all text |
| `src/UhbTool.App` | WPF interface and Windows actions |
| `tests` | Core tests, and Windows tests that run in CI |

Installer types and known products are listed at the top of `src/UhbTool.Core/InstallerDetector.cs`. To check them against real downloads, run the Build workflow by hand or put `[installers]` in a commit message.

To add a language string, edit `src/UhbTool.Core/Text.cs`. The default programs are in `src/UhbTool.Core/default-catalog.json`.
