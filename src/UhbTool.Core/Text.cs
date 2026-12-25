using System.Globalization;

namespace UhbTool.Core;

/// <summary>A message that is put into words only when shown, so it can switch language.</summary>
public sealed record Msg(string Key, params object[] Args)
{
    public string In(string language) => Text.Get(Key, language, Args);
}

public static class Text
{
    /// <summary>The name to show. A mark keeps "Notepad++" from turning into "++Notepad" inside Arabic text.</summary>
    public static string PickName(string name, string nameAr, string language) =>
        language != "ar" ? name : nameAr != "" ? nameAr : name.Length > 0 && !char.IsLetterOrDigit(name[^1]) ? name + "\u200E" : name;

    public static IReadOnlyDictionary<string, (string Ar, string En)> All => Table;

    public static string Get(string key, string language, params object[] args)
    {
        if (!Table.TryGetValue(key, out var entry)) return key;
        var text = language == "ar" ? entry.Ar : entry.En;
        return args.Length == 0 ? text : string.Format(CultureInfo.InvariantCulture, text, args);
    }

    private static readonly Dictionary<string, (string Ar, string En)> Table = new()
    {
        // Main window
        ["app.title"] = ("أداة تجهيز الأجهزة", "Device Setup Tool"),
        ["app.groups"] = ("مجموعات الأجهزة", "Device groups"),
        ["app.manage"] = ("إدارة البرامج", "Manage programs"),
        ["app.language"] = ("English", "العربية"),
        ["app.demo"] = ("وضع التجربة: لن يتغير شيء في هذا الجهاز.", "Demo mode: nothing on this device will change."),
        ["app.alreadyRunning"] = ("الأداة مفتوحة بالفعل.", "The tool is already open."),
        ["app.crash"] = ("حدث خطأ غير متوقع: {0}", "Something unexpected went wrong: {0}"),
        ["section.interactive"] = ("تحتاج وجودك (تبدأ أولًا)", "Need you at the device (run first)"),
        ["section.automatic"] = ("تعمل تلقائيًا", "Run on their own"),
        ["section.sensitive"] = ("حساسة (اخترها بنفسك)", "Sensitive (choose these yourself)"),
        ["review.selectAll"] = ("تحديد كل الجاهز", "Select all ready"),
        ["review.clear"] = ("إلغاء التحديد", "Clear selection"),
        ["review.refresh"] = ("إعادة الفحص", "Check again"),
        ["review.start"] = ("ابدأ التجهيز ({0})", "Start setup ({0})"),
        ["review.closeApps"] = ("إغلاق البرامج المفتوحة قبل البدء", "Close open programs before starting"),
        ["review.counts"] = ("{0} جاهزة، {1} مثبّتة، {2} غير متاحة", "{0} ready, {1} installed, {2} unavailable"),
        ["review.newFiles"] = ("ملفات جديدة في setupFiles لم تُضف بعد: {0}. أضفها من «إدارة البرامج».", "New files in setupFiles are not added yet: {0}. Add them in Manage programs."),
        ["review.checking"] = ("جارٍ فحص الجهاز…", "Checking this device…"),
        ["review.empty"] = ("لا توجد مهام في هذه المجموعة. أضفها من «إدارة البرامج».", "This group has no tasks. Add some in Manage programs."),
        ["review.noGroups"] = ("لا توجد مجموعات. أضف واحدة من «إدارة البرامج».", "There are no groups. Add one in Manage programs."),
        ["run.progress"] = ("{0} من {1}", "{0} of {1}"),
        ["run.waiting"] = ("في الانتظار", "Waiting"),
        ["run.working"] = ("جارٍ العمل", "Working"),
        ["run.installing"] = ("جارٍ التثبيت", "Installing"),
        ["run.interactive"] = ("أكمل التثبيت في النافذة المفتوحة", "Finish the setup in the window that opened"),
        ["run.verifying"] = ("جارٍ التحقق من التثبيت", "Checking the installation"),
        ["run.stop"] = ("إيقاف", "Stop"),
        ["run.stopping"] = ("سيتوقف بعد المهمة الحالية", "Will stop after the current task"),
        ["run.appsLeft"] = ("بعض البرامج ما زالت مفتوحة: {0}. احفظ عملك وأغلقها، ثم ابدأ من جديد.", "Some programs are still open: {0}. Save your work and close them, then start again."),
        ["done.title"] = ("انتهى التجهيز", "Setup finished"),
        ["done.retry"] = ("إعادة غير المكتمل ({0})", "Retry unfinished ({0})"),
        ["done.report"] = ("فتح التقرير", "Open report"),
        ["done.back"] = ("العودة للمهام", "Back to tasks"),
        ["done.reportFailed"] = ("تعذّر حفظ التقرير: {0}", "The report could not be saved: {0}"),
        ["done.openFailed"] = ("تعذّر فتح الملف: {0}", "The file could not be opened: {0}"),

        ["restart.button"] = ("إعادة تشغيل الجهاز", "Restart device"),
        ["restart.title"] = ("إعادة تشغيل الجهاز الآن؟", "Restart the device now?"),
        ["restart.body"] = ("ستُغلق كل البرامج المفتوحة. احفظ عملك أولًا. تقرير التجهيز محفوظ.", "All open programs will close. Save your work first. The setup report is already saved."),
        ["restart.confirm"] = ("أعد التشغيل", "Restart"),
        ["restart.failed"] = ("تعذّرت إعادة التشغيل: {0}. أعد التشغيل من قائمة ابدأ.", "The device could not be restarted: {0}. Restart it from the Start menu."),
        ["restart.demo"] = ("في وضع التجربة لا يُعاد تشغيل الجهاز.", "Demo mode does not restart the device."),
        ["account.other"] = ("تعمل الأداة بحساب {0}، والجهاز مفتوح بحساب {1}. هذه المهام ستُطبَّق على {0} فقط: {2}. لتصل إلى {1}، شغّل الأداة من حسابه بعد منحه صلاحية المشرف مؤقتًا.",
            "The tool is running as {0}, but {1} is signed in. These tasks will apply only to {0}: {2}. To reach {1}, run the tool from that account after making it an administrator for now."),

        // Task states
        ["state.checking"] = ("جارٍ الفحص", "Checking"),
        ["state.ready"] = ("جاهزة", "Ready"),
        ["state.done"] = ("منجزة مسبقًا", "Already done"),
        ["state.installed"] = ("مثبّت مسبقًا", "Already installed"),
        ["state.missing"] = ("الملف غير موجود: {0}", "File not found: {0}"),
        ["state.unknownAction"] = ("مهمة غير معروفة: {0}", "Unknown task: {0}"),

        // Results
        ["outcome.Succeeded"] = ("نجح", "Succeeded"),
        ["outcome.Failed"] = ("فشل", "Failed"),
        ["outcome.Skipped"] = ("تم تخطيه", "Skipped"),
        ["outcome.NotRun"] = ("لم يُنفَّذ", "Not run"),
        ["result.ok"] = ("تم التثبيت والتحقق منه", "Installed and verified"),
        ["result.learned"] = ("تم التثبيت، وحُفظ مسار التحقق للأجهزة القادمة", "Installed; its verification path was saved for the next devices"),
        ["result.okWithCode"] = ("تم التثبيت، لكن المثبّت أعاد الرمز {0}", "Installed, though the installer returned code {0}"),
        ["result.unverified"] = ("انتهى المثبّت دون أخطاء، ولا يوجد مسار للتحقق", "The installer reported no errors; there is no path to verify"),
        ["result.notFound"] = ("انتهى المثبّت، لكن البرنامج غير موجود في: {0}", "The installer finished, but the program is not in: {0}"),
        ["result.exitCode"] = ("توقف المثبّت بالرمز {0}", "The installer stopped with code {0}"),
        ["result.userCancelled"] = ("أُلغي التثبيت من نافذة المثبّت", "The setup was cancelled in its window"),
        ["result.installerBusy"] = ("يوجد تثبيت آخر قيد العمل في ويندوز. انتظر حتى ينتهي ثم أعد المحاولة", "Windows is busy with another installation. Wait for it to finish, then retry"),
        ["result.otherVersion"] = ("توجد نسخة أخرى من البرنامج. أزلها ثم أعد المحاولة", "Another version is installed. Remove it, then retry"),
        ["result.notApplicable"] = ("هذا التحديث لا يناسب إصدار ويندوز على الجهاز", "This update does not apply to this version of Windows"),
        ["result.timeout"] = ("تجاوز المهلة ({0} دقيقة) فأُوقف", "Stopped after exceeding its {0} minute limit"),
        ["result.stopped"] = ("أوقفته أنت قبل أن يكتمل", "You stopped it before it finished"),
        ["result.notRun"] = ("توقف التجهيز قبل الوصول إليه", "Setup stopped before reaching it"),
        ["result.error"] = ("خطأ: {0}", "Error: {0}"),

        // Built-in actions
        ["admin.done"] = ("أُضيف الحساب Admin بصلاحية مشرف", "The Admin account was added as an administrator"),
        ["admin.noPassword"] = ("لم تُحدَّد كلمة مرور للحساب", "No password was given for the account"),
        ["settings.done"] = ("ضُبطت الإعدادات. تظهر كاملة بعد تسجيل الخروج والدخول", "Settings applied. Sign out and in to see all of them"),
        ["desktop.done"] = ("رُتّب سطح المكتب", "The desktop was tidied"),
        ["bootlogo.done"] = ("انتهى مُعِدّ شعار الإقلاع. أعد التشغيل للتأكد من ظهوره", "The boot logo setup closed. Restart to confirm the logo appears"),
        ["bootlogo.missing"] = ("HackBGRT غير موجود في data\\bootLogo", "HackBGRT is not in data\\bootLogo"),
        ["bootlogo.secureBoot"] = ("التمهيد الآمن (Secure Boot) مفعّل، وتغيير الشعار قد يمنع الإقلاع", "Secure Boot is on, so changing the logo could stop the device from starting"),
        ["bootlogo.notUefi"] = ("هذا الجهاز لا يعمل بنظام UEFI", "This device does not use UEFI"),
        ["disk.done"] = ("أُنشئ القسم BackupDrive ({0}:) بحجم {1} جيجابايت", "Created BackupDrive ({0}:), {1} GB"),
        ["disk.unsupportedSize"] = ("حجم القرص {0} جيجابايت خارج الأحجام المدعومة", "The disk is {0} GB, outside the supported sizes"),
        ["disk.mbrFull"] = ("القرص من نوع MBR ولا يقبل قسمًا إضافيًا", "This MBR disk cannot hold another partition"),
        ["disk.notEnough"] = ("القسم الجديد يحتاج {0} جيجابايت، والمتاح بأمان {1} جيجابايت", "The new partition needs {0} GB; only {1} GB can be freed safely"),
        ["disk.unreadable"] = ("تعذّرت قراءة معلومات القرص: {0}", "Disk details could not be read: {0}"),
        ["disk.changed"] = ("تغيّرت أحجام القرص منذ تأكيدك، فلم يُنفَّذ التقسيم. أعد المحاولة", "Disk sizes changed since you confirmed, so nothing was done. Try again"),
        ["disk.notConfirmed"] = ("لم يُؤكَّد التقسيم", "Partitioning was not confirmed"),
        ["disk.failed"] = ("فشل التقسيم: {0}", "Partitioning failed: {0}"),

        // Dialogs
        ["dialog.cancel"] = ("إلغاء", "Cancel"),
        ["dialog.ok"] = ("حسنًا", "OK"),
        ["dialog.save"] = ("حفظ", "Save"),
        ["stop.title"] = ("إيقاف التجهيز؟", "Stop the setup?"),
        ["stop.body"] = ("الأفضل أن تنتهي المهمة الحالية أولًا. إيقافها فورًا قد يترك برنامجًا نصف مثبّت.", "It is best to let the current task finish. Stopping it now can leave a program half installed."),
        ["stop.after"] = ("أوقف بعد المهمة الحالية", "Stop after this task"),
        ["stop.now"] = ("أوقف فورًا", "Stop now"),
        ["stop.noForce"] = ("تقسيم القرص جارٍ، ولا يمكن إيقافه بأمان. انتظر حتى ينتهي.", "The disk is being partitioned and cannot be stopped safely. Wait for it to finish."),
        ["disk.title"] = ("تقسيم القرص", "Split the disk"),
        ["disk.body"] = ("سيُصغَّر القسم C ويُنشأ قسم جديد. ملفاتك تبقى مكانها، لكن خذ نسخة احتياطية من أي شيء مهم أولًا.", "Drive C will shrink and a new partition will be created. Files stay in place, but back up anything important first."),
        ["disk.sizes"] = ("القسم C: من {0} إلى {1} جيجابايت\nBackupDrive: ‏{2} جيجابايت", "Drive C: from {0} to {1} GB\nBackupDrive: {2} GB"),
        ["disk.confirm"] = ("قسّم القرص", "Split the disk"),
        ["disk.skip"] = ("تابع بدون التقسيم", "Skip splitting"),
        ["admin.title"] = ("كلمة مرور الحساب Admin", "Password for the Admin account"),
        ["admin.body"] = ("سيُنشأ حساب محلي بصلاحية مشرف. لا تُحفظ كلمة المرور في الأداة.", "A local administrator account will be created. The tool does not store this password."),
        ["login.title"] = ("إدارة البرامج", "Manage programs"),
        ["login.body"] = ("أدخل كلمة مرور الأداة.", "Enter the tool password."),
        ["login.wrong"] = ("كلمة المرور غير صحيحة.", "That password is not correct."),
        ["login.unreadable"] = ("ملف الإعدادات data\\settings.json تالف أو لا يمكن قراءته. أصلحه أو احذفه لتعيين كلمة مرور جديدة.", "The settings file data\\settings.json is damaged or cannot be read. Repair it, or delete it to set a new password."),
        ["login.open"] = ("دخول", "Open"),
        ["password.new"] = ("تعيين كلمة مرور الأداة", "Set the tool password"),
        ["password.body"] = ("تحمي قائمة البرامج من التعديل، وتعمل على كل جهاز تشغّل الأداة عليه.", "It protects the program list from changes and works on every device you use the tool on."),
        ["password.change"] = ("تغيير كلمة المرور", "Change password"),
        ["password.field"] = ("كلمة المرور", "Password"),
        ["password.repeat"] = ("أعد كتابتها", "Repeat it"),
        ["password.short"] = ("استخدم {0} أحرف على الأقل.", "Use at least {0} characters."),
        ["password.mismatch"] = ("كلمتا المرور غير متطابقتين.", "The two passwords do not match."),
        ["password.empty"] = ("اكتب كلمة مرور.", "Enter a password."),

        // Editor
        ["editor.programs"] = ("البرامج", "Programs"),
        ["editor.groups"] = ("المجموعات", "Groups"),
        ["editor.addProgram"] = ("إضافة برنامج", "Add program"),
        ["editor.addNew"] = ("إضافة الملفات الجديدة ({0})", "Add new files ({0})"),
        ["editor.added"] = ("عدد البرامج المضافة: {0}. راجع المجموعات والخيارات ثم احفظ.", "Programs added: {0}. Review the groups and options, then save."),
        ["editor.inGroups"] = ("يظهر في المجموعات", "Shown in groups"),
        ["editor.fileHint"] = ("الرمز * يغني عن رقم الإصدار، فتُستخدم أحدث نسخة موجودة.", "* stands for the version, so the newest file present is used."),
        ["editor.addGroup"] = ("إضافة مجموعة", "Add group"),
        ["editor.delete"] = ("حذف", "Delete"),
        ["editor.nameEn"] = ("الاسم بالإنجليزية", "Name in English"),
        ["editor.nameAr"] = ("الاسم بالعربية (اختياري)", "Name in Arabic (optional)"),
        ["editor.file"] = ("ملف التثبيت", "Installer file"),
        ["editor.browse"] = ("اختيار…", "Browse…"),
        ["editor.args"] = ("خيارات التثبيت الصامت", "Silent install options"),
        ["editor.verify"] = ("مسار التحقق (اتركه فارغًا ليُحفظ بعد أول تثبيت)", "Verification path (leave empty to save it after the first install)"),
        ["editor.interactive"] = ("يحتاج وجود الفني", "Needs the technician"),
        ["editor.sensitive"] = ("حساس: لا يدخل في تحديد الكل", "Sensitive: leave out of select all"),
        ["editor.timeout"] = ("المهلة بالدقائق", "Time limit in minutes"),
        ["editor.members"] = ("مهام المجموعة", "Tasks in this group"),
        ["editor.builtIn"] = ("هذه مهمة تنفذها الأداة نفسها، فلا ملف تثبيت لها.", "The tool does this task itself, so it has no installer."),
        ["editor.multiStep"] = ("لهذا البرنامج أكثر من ملف تثبيت أو إعداد خاص. عدّل خطواته في data\\catalog.json.", "This program has several installers or a special setup. Edit its steps in data\\catalog.json."),
        ["editor.newProgram"] = ("New program", "New program"),
        ["editor.newGroup"] = ("New group", "New group"),
        ["editor.copyFailed"] = ("تعذّر نسخ الملف إلى setupFiles: {0}", "The file could not be copied to setupFiles: {0}"),
        ["editor.fileExists"] = ("يوجد ملف آخر بالاسم {0} في setupFiles. غيّر اسم الملف ثم اختره من جديد.", "setupFiles already has a different file named {0}. Rename yours, then choose it again."),
        ["editor.saveFailed"] = ("تعذّر الحفظ: {0}", "Could not save: {0}"),
        ["editor.badTimeout"] = ("اكتب مهلة «{0}» كعدد دقائق من 1 إلى 600.", "Enter the time limit for {0} as 1 to 600 minutes."),
        ["editor.discard"] = ("لديك تعديلات غير محفوظة. هل تريد تجاهلها؟", "You have unsaved changes. Discard them?"),
        ["editor.discardYes"] = ("تجاهل التعديلات", "Discard changes"),
        ["editor.keep"] = ("متابعة التعديل", "Keep editing"),

        // Installer detection
        ["detect.button"] = ("تعرّف تلقائي", "Detect options"),
        ["detect.common"] = ("خيارات شائعة", "Common options"),
        ["detect.use"] = ("استخدم المقترح", "Use suggestion"),
        ["detect.filled"] = ("النوع: {0}. عُبّئت الخيارات تلقائيًا.", "Type: {0}. Options filled in."),
        ["detect.same"] = ("النوع: {0}. الخيارات الحالية مطابقة للمقترح.", "Type: {0}. Your options match the suggestion."),
        ["detect.differs"] = ("النوع: {0}. خياراتك باقية كما هي، والمقترح:", "Type: {0}. Your options were kept. Suggested:"),
        ["detect.guess"] = ("النوع المرجّح: {0}. جرّب التثبيت للتأكد من الخيارات.", "Probably {0}. Try the installation to confirm the options."),
        ["detect.noOptions"] = ("النوع: {0}. لا يحتاج خيارات.", "Type: {0}. No options needed."),
        ["detect.interactive"] = ("{0} لا يدعم التثبيت الصامت، فحُدّد أنه يحتاج وجود الفني.", "{0} has no silent mode, so it was marked as needing the technician."),
        ["detect.unknown"] = ("لم يُتعرَّف على المثبّت. حُدّد أنه يحتاج وجود الفني. إن وجدت له خيارًا صامتًا فاكتبه وألغِ التحديد.", "This installer was not recognised. It was marked as needing the technician. If you find a silent option, enter it and clear that mark."),
        ["detect.noFile"] = ("الملف غير موجود في setupFiles: {0}", "The file is not in setupFiles: {0}"),
        ["detect.failed"] = ("تعذّرت قراءة الملف: {0}", "The file could not be read: {0}"),
        ["trial.button"] = ("جرّب التثبيت", "Try it"),
        ["trial.title"] = ("تجربة التثبيت على هذا الجهاز؟", "Try the installation on this device?"),
        ["trial.body"] = ("سيُثبَّت {0} فعليًا هنا، لمعرفة هل يعمل بصمت ولإيجاد مسار التحقق. لا تلمس أي نافذة تظهر.", "{0} will really be installed here, to see whether it runs silently and to find its verification path. Leave any window that appears alone."),
        ["trial.start"] = ("ثبّت الآن", "Install now"),
        ["trial.running"] = ("جارٍ تجربة التثبيت…", "Trying the installation…"),
        ["trial.stop"] = ("إيقاف التجربة", "Stop the trial"),
        ["trial.stopped"] = ("أُوقفت التجربة. قد يكون البرنامج نصف مثبّت على هذا الجهاز.", "The trial was stopped. The program may be half installed on this device."),
        ["trial.silent"] = ("اكتمل التثبيت بصمت.", "It installed silently."),
        ["trial.window"] = ("اكتمل التثبيت، لكن ظهرت نافذة: {0}. قد لا تكون الخيارات صامتة.", "It installed, but a window appeared: {0}. The options may not be silent."),
        ["trial.code"] = ("انتهى المثبّت بالرمز {0}.", "The installer ended with code {0}."),
        ["trial.path"] = ("عُبّئ مسار التحقق.", "The verification path was filled in."),
        ["trial.foundPath"] = ("مسار التثبيت: {0}", "Installed in: {0}"),
        ["trial.noPath"] = ("لم يسجّل ويندوز برنامجًا جديدًا، فربما كان مثبّتًا من قبل. اكتب مسار التحقق بنفسك.", "Windows did not register a new program; it may have been installed already. Enter the verification path yourself."),

        // Catalogue
        ["catalog.noName"] = ("يوجد عنصر بلا اسم.", "An item has no name."),
        ["catalog.duplicate"] = ("«{0}» مكرر.", "{0} appears twice."),
        ["catalog.noFile"] = ("لم يُحدَّد ملف تثبيت لـ «{0}».", "{0} has no installer file."),
        ["catalog.badType"] = ("ملف «{0}» غير مدعوم: {1}. الأنواع المدعومة: exe وmsi وmsp وmsu وmsix وappx وps1 وbat وcmd وreg وzip.", "{0} uses an unsupported file: {1}. Use exe, msi, msp, msu, msix, appx, ps1, bat, cmd, reg or zip."),
        ["catalog.noExtract"] = ("«{0}» ملف مضغوط ولم يُحدَّد مجلد فكّه. أضف extractTo في data\\catalog.json.", "{0} is a zip with no destination folder. Add extractTo in data\\catalog.json."),
        ["catalog.unknown"] = ("المجموعة «{0}» تشير إلى برنامج غير موجود: {1}", "Group {0} refers to a program that does not exist: {1}"),
        ["catalog.usedBackup"] = ("ملف البرامج تالف، فاستُخدمت النسخة الاحتياطية. حُفظ التالف باسم catalog.json.damaged.", "The program list was damaged, so the backup was used. The damaged file was kept as catalog.json.damaged."),
        ["catalog.usedDefault"] = ("ملف البرامج تالف، فاستُخدمت القائمة الأصلية. حُفظ التالف باسم catalog.json.damaged.", "The program list was damaged, so the original list was used. The damaged file was kept as catalog.json.damaged."),

        // Report
        ["report.title"] = ("تقرير تجهيز الجهاز", "Device setup report"),
        ["report.device"] = ("الجهاز", "Device"),
        ["report.group"] = ("المجموعة", "Group"),
        ["report.date"] = ("التاريخ", "Date"),
        ["report.summary"] = ("نجح {0}، فشل {1}، تم تخطي {2}، لم يُنفَّذ {3}", "{0} succeeded, {1} failed, {2} skipped, {3} not run"),
        ["report.restart"] = ("أعد تشغيل الجهاز لإكمال التثبيت.", "Restart the device to finish installing."),
        ["report.task"] = ("المهمة", "Task"),
        ["report.result"] = ("النتيجة", "Result"),
        ["report.detail"] = ("التفاصيل", "Details"),
        ["report.time"] = ("المدة", "Time"),
    };
}
