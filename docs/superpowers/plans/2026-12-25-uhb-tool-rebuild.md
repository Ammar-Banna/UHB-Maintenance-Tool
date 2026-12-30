# UHB Maintenance Tool Rebuild: Implementation Plan

> وثيقة تاريخية من مرحلة التصميم. تغيّرت الأداة بعدها، والمرجع الحالي هو README والكود.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** Replace the PowerShell tool with a portable, reliable, bilingual Windows app.

**Architecture:** `UhbTool.Core` (net10.0, no Windows dependency) holds the catalogue, engine, disk planning, password, text and reports, behind the `IHost` and `IBuiltInAction` interfaces. `UhbTool.App` (WPF) implements those for Windows, plus a simulated host for demo mode.

**Tech Stack:** C#, .NET 10, WPF, xUnit, GitHub Actions (windows-latest).

**Spec:** `docs/superpowers/specs/2026-12-25-uhb-tool-rebuild-design.md`

## Global Constraints
- win-x64, self-contained single file, `requireAdministrator`.
- No key simulation. No task reports success without verification when it has a verification path.
- Every user-facing string exists in Arabic and English.

## Review Focus
1. Installer exits before its child finishes: wait for the verification path (Task 2).
2. Installer hangs: time limit, and "stop now" kills it (Task 2).
3. Damaged catalogue file: load the backup, never overwrite silently (Task 1).
4. Disk too full or an unusual size: refuse with a reason (Task 3).
5. USB is read-only when saving the report: the run result stays on screen (Task 5).

### Task 1: Catalogue
**Files:** `src/UhbTool.Core/{Models,CatalogStore}.cs`, `default-catalog.json`; test `CatalogTests.cs`
**Produces:** `Catalog{Programs,Groups}`, `ProgramDef`, `InstallStep`, `GroupDef`, `CatalogStore.Load()/Save()`
- [x] Tests: default has 3 groups with every old task; round trip; corrupt file falls back to backup; validation rejects duplicates and unknown references
- [x] Implement, pass, commit

### Task 2: Engine
**Files:** `src/UhbTool.Core/{Host,CommandBuilder,TaskInspector,RunEngine}.cs`; test `EngineTests.cs`
**Produces:** `IHost`, `IBuiltInAction`, `CommandBuilder.Build(step, path)`, `TaskInspector.Inspect(program)`, `RunEngine.RunAsync(programs, inputs, progress, control)`
- [x] Tests: MSI/EXE/PS1 commands with spaces; skip installed; failure continues; exit codes; late verification; timeout; stop after current; stop now; ordering; optional step
- [x] Implement, pass, commit

### Task 3: Disk plan, password, text, report
**Files:** `src/UhbTool.Core/{DiskPlan,PasswordHash,Text,Report}.cs`; tests of the same names
- [x] Tests: size tiers 256/512/1000 GB; refusal cases; hash verify; same keys in both languages; HTML escaping
- [x] Implement, pass, commit

### Task 4: Windows services
**Files:** `src/UhbTool.App/Services/*`
- [x] `WindowsHost`, built-in actions (admin user, settings, disk, desktop, boot logo), `DemoHost`; build; commit

### Task 5: Interface
**Files:** `src/UhbTool.App/{MainWindow,Dialogs,Editor}*`
- [x] Groups, review, live run, results, editor, both languages; screenshots reviewed; commit

### Task 6: Delivery
- [x] CI builds, tests, captures screenshots and publishes the app; README; remove old scripts; commit
