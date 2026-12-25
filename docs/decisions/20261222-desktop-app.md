# Desktop app

Source: the first design of the app, the install step, and the look and feel of the app. Only the owner's decisions are here.

## 1. What draws the windows?

**Decision:** Avalonia (the owner, 2026-12-22).

**Alternatives**
- **Avalonia (chosen):** no browser inside the app; the screens are drawn anew instead of reusing the web mockups.
- Blazor in a WPF window: the mockups could be reused, but the browser inside sends diagnostic data to Microsoft.

**Why:** nothing in the app can send data by itself. **Undo:** expensive, all screens are built again.

## 2. Where does the app run?

**Decision:** on the owner's own PC, not on a server, unless the data is provably protected there (the owner, 2026-12-22).

**Alternatives**
- **On the PC (chosen):** no server, so no phone or browser access.
- On a server: reachable anywhere, but whoever controls the server can send changed code that takes the key.

**Why:** the design found that protection on a server cannot be proven. **Undo:** a new design.

## 3. How does the app open?

**Decision:** with the Windows sign-in (the owner, 2026-12-22).

**Alternatives**
- **The Windows sign-in (chosen):** no question at the start, but anyone at the unlocked PC, and any program that runs as the owner, can open the data.
- A password at each start (advised): one question at each start.

**Why:** no question at the start. **Undo:** easy, a password can be added.

## 4. How is the app installed?

**Decision:** one command in the project now, a setup file later (the owner, 2026-12-25).

**Alternatives**
- **The command now, the setup file later (chosen):** the setup file becomes its own piece of work.
- One command that builds and installs: needs the developer tools, so only for PCs one develops on.
- A setup file to download: needs no developer tools and also works on a partner's PC, but takes a Windows build job, releases and an installer tool.

**Why:** the owner expects a shortcut, and a setup file is only needed once the app goes to another PC. **Undo:** easy.

## 5. Who updates the installed app after a change?

**Decision:** the autopilot, the owner's build automation, after each change to the app (the owner, 2026-12-25).

**Alternatives**
- **The autopilot (chosen):** skips an update while the app is open and tries again after the next change.
- Only when the owner asks or runs it: a backup can be made first, but the copy gets old.

**Why:** the installed app is always the newest. A new version can change the database, and an older version then refuses it. **Undo:** easy; a changed database needs a backup from before.

## 6. Does the app show in Windows' list of installed apps?

**Decision:** yes, with an Uninstall button (the owner, 2026-12-25).

**Alternatives**
- **Yes, like any other app (chosen):** a few registry values for the user's account, and a removal that never touches the data.
- No (advised): the instructions say which folder and shortcut to delete, and nothing goes in the registry.

**Why:** not recorded. **Undo:** easy.

## 7. Does the app get a button for the recovery key?

**Decision:** no; the panel says to keep the key on paper (the owner, 2026-12-25).

**Alternatives**
- **No button (chosen).**
- A button that makes and shows a new key once: the old one then opens only older backups.

**Why:** nothing changes in how the data is protected. **Undo:** easy, the button can come later.
