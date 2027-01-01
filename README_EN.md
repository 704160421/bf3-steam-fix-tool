# Battlefield 3 Launch Fix Tool (Steam) v1.4.1

[中文说明](README.md) | English

![Screenshot](docs/screenshot.png)

A repair tool for the Steam version of Battlefield 3: automatic
diagnostics plus one-click fixes organised by symptom.

## Download

Grab the latest zip from this repo's Releases page, extract it, and
run `BF3FixTool.exe`. Or download the source and run `START.bat`,
which compiles the tool on the spot with the compiler built into
Windows.

## How to use

1. Run `BF3FixTool.exe` (Windows 10/11 ship .NET Framework 4.x, so
   nothing to install; `START.bat` is the fallback entry point).
2. Check the automatic diagnostics panel on the left.
3. Click "一键启动战地3" (one-click launch) at the top. If the game
   still won't start, click the fix button matching your symptom.
4. Still stuck? Click "复制诊断报告" (copy diagnostic report) and
   send the report to whoever is helping you.

Note: the tool's UI is currently in Chinese.

If you have the community `Frostbite_Fix_BF3.exe` (the "Frostbite
fix"), put it in the same folder as this tool. One-click launch will
start it as administrator in the background before launching Steam,
so you don't have to remember the order. This tool does not include
or redistribute that program.

## What is the built-in Frostbite guardian?

On Chinese Windows, the ™ in the game window title gets mangled by
the GBK code page. The engine then can't find its own window and
DirectX dies with `DXGI_ERROR_INVALID_CALL`. The built-in guardian
watches for the bf3.exe window the moment it appears and rewrites
the title to the exact Unicode string `Battlefield 3™`. It does not
inject into the process or modify game files, and it logs the window
class and title it saw to help with troubleshooting.

If the guardian can't suppress the DX error on your machine, two
fallbacks remain:

- Run the original community Frostbite fix (the tool can launch it
  for you).
- Symptom 2's "system locale to English" option: a root fix that
  needs a restart and can be reverted.

## Symptoms covered

- Clicking launch in Battlelog does nothing (stale processes /
  browser extension blocking → private/incognito window)
- DirectX error / instant crash on launch (Chinese-locale title
  problem)
- EA permission / activation / licence errors (clears the .dlf
  licence cache, with backup)
- EA App won't open / spins forever (official App Recovery cache
  clear)
- Stuck on "Joining server" (Windows 7 compatibility toggle /
  overlay conflicts)
- Kicked by PunkBuster (PB services + firewall rules / PBSetup
  entry point)
- Corrupt files (Steam verify), corrupt settings (backup + reset),
  missing VC++ runtimes

It also checks, field by field, whether Chinese characters in your
device name, Windows username, profile folder, account display
name, or game/Steam paths could be breaking the old EA DRM — and
tells you which ones actually matter (device name and paths do;
the display name doesn't).

## Safety

- The tool itself runs unelevated. Only fixes that need admin rights
  trigger a single UAC prompt for that one action, so Steam / EA /
  browser privilege levels don't clash.
- Everything deleted is backed up first, under
  `%AppData%\BF3FixTool\Backups`.
- It does not modify game files, never touches account passwords,
  and uploads nothing (it only opens official EA / Microsoft /
  PunkBuster pages).
- Source is a single file, `src/Program.cs`; build it yourself with
  `build.bat` to verify.

## Known limitations

- The built-in guardian is a new implementation and may not suppress
  the DX error on every machine; use the original fix or the locale
  change then. The log helps pinpoint where it fails.
- Wrong EA account, Battlelog server outages and network problems
  can't be fixed by this tool, but the diagnostics and log show
  which layer you're stuck at.
- EA App detection only covers the two default install paths.

## Changelog (summary)

- v1.4.1 — Full audit fixes: VC++ 2010 detection only accepts the
  x86 DLL in SysWOW64 (no more false "installed" from the x64 copy
  in System32); the activation one-click flow stops and reports if
  UAC is cancelled instead of pretending to continue; manual EA
  cache clearing logs explicitly when no cache path is found;
  failed commands are flagged in the log; "restore all changes"
  wording corrected (firewall rules / PB services / settings
  backups are outside its scope).
- v1.4.0 — Tech HUD UI: deep navy, cyan accent, grid backdrop,
  terminal log; layout re-planned as status (diagnostics, left) →
  actions (symptom cards, right) → feedback (terminal, bottom).
  Fixed black corners on rounded buttons under Windows painting.
- v1.3.2 — Fixed ghosting/overlap on Windows (transparent WinForms
  controls don't repaint on scroll) with opaque frosted-glass
  simulation.
- v1.3.1 — Fixed VC++ 2005/2008 x86 false "missing": those DLLs
  live in WinSxS side-by-side assemblies, not SysWOW64. Detection
  now checks WinSxS plus the registry VCRedist Installed marker.
- v1.3.0 — iOS 26 Liquid Glass UI attempt.
- v1.2.0 — Apple-style light minimal UI.
- v1.1.0 — Modernised UI; added the name/path Chinese check shown
  in diagnostics, the report, and step 0 of the activation flow.
- v1.0.5 — Desktop one-click-launch shortcut (`--launch`): starts
  the guardian, launches via Steam, minimises the tool.
- v1.0.4 — Fixed startup crash from a Mono/.NET Core-only API
  (`String.TrimEnd(Char)`) absent from .NET Framework.
- v1.0.3 — Crash logging to `%AppData%\BF3FixTool\crash.log`;
  `REBUILD.bat` recompiles locally with Windows' built-in compiler.
- v1.0.1 — One-click activation-popup sequence: kill game/EA
  processes, back up and clear the licence cache, clear EA cache,
  fix the registry install path, reopen EA App, relaunch via Steam.
  Never enter a product key or EA password in the old DRM window —
  the Steam version has no key to enter.
- v1.0.0 — Initial release: auto-detection, one-click launch
  (guardian + optional original fix + Steam), seven symptom fix
  groups.
