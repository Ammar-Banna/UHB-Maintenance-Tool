# UHB Maintenance Tool: rebuild design

> وثيقة تاريخية من مرحلة التصميم. تغيّرت الأداة بعدها، والمرجع الحالي هو README والكود.

**Status:** approved 2026-12-25.

## Intent
A technician plugs a USB stick into a University of Hafr Al Batin device, picks its group (staff, laptop, lab), and gets it prepared with a result they can trust. The device may have no internet.

## Goals
- Portable Windows app: runs from USB, no installation, no runtime needed. Arabic (default, RTL) and English.
- Every task shows its state before starting: ready, already installed, or files missing.
- Live progress per task; one failure never stops the rest; the run can be stopped.
- Report: succeeded, failed with reason, skipped. Failed tasks can be retried. Saved under the device name.
- Disk partitioning and boot logo are never part of "select all". Partitioning shows sizes and needs confirmation.
- Open programs are closed only when the technician asks, and politely (they can still save).
- Groups and programs are edited in the app behind a password chosen on first use, valid on every device.
- The three groups and all their tasks carry over, with catalogue mistakes fixed.

## Non-goals
Network/remote deployment, downloading installers, updating programs, domain join, importing an edited old XML.

## Anti-goals
Simulated key presses. Reporting success that was not verified. Losing a user's data.

## Constraints
- C#, .NET 10, WPF, win-x64, self-contained single file, requires administrator.
- Installers are not in the repository. Final check on a real Windows device is the owner's.

## Approaches
1. **Rebuild in C#/WPF (chosen).** Responsive UI, testable logic, one executable. Costs a build step.
2. Refactor the PowerShell/WinForms script. Editable in Notepad, but keeps the freezing UI and is hard to test.
3. Web/Electron UI. Heavy, and gains nothing for a tool that needs system access.

## Behaviour decisions
- **Order:** tasks needing the technician first, then automatic tasks, then disk partitioning.
- **Success:** the program was absent, the installer ran, and its verification path now exists. Installers may return early, so verification is polled after exit. Exit codes 3010/1641 mean "restart needed".
- **Assisted tasks:** installers formerly driven by key presses open normally and the technician completes them.
- **Password:** PBKDF2 hash in `data/settings.json`. It protects against accidental edits, not against someone who can edit the USB.
- **Local admin password:** asked before the run, never stored.
- **Hidden work at exit** in the old tool (desktop shortcuts, Apex One copy) becomes a visible task.
- **Demo mode** (`--demo`): simulates everything, changes nothing.
