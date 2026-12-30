# Installer detection: design

> وثيقة تاريخية من مرحلة التصميم. تغيّرت الأداة بعدها، والمرجع الحالي هو README والكود.

**Status:** approved 2026-12-25 (automatic detection with a trial button, and the widest practical coverage).

## Intent
The technician adds an installer without having to know its silent options.

## Behaviour
- Choosing a file identifies it and fills in the options. Options typed by hand are never replaced; the suggestion is shown beside them.
- Three layers, most specific first: known products, then installer engines, then file types.
- Installers known to have no silent mode are marked "needs the technician".
- An unknown installer says so. A list of common options is always available.
- "Try it" really installs on this device, after confirmation. It reports the exit code, any window that appeared, and fills in an empty verification path.

## Approaches
1. **Offline signatures (chosen).** Works from the USB without internet.
2. winget manifests. Accurate, but needs internet and misses many programs.
3. Running the installer with `/?`. Rejected: many installers start installing.

## Avoiding false matches
Markers are searched in the program part of the file. The attached payload can carry other installers, so only the first part of it is searched, and only for markers that belong there.
