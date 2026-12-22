# Desktop app

Source: the first design of the app. Only the owner's decisions are here.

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
