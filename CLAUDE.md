# taskbar-system-temp-widget

A small Widget on the second monitor's Windows 11 taskbar showing live CPU, GPU and System temperatures for one specific PC (Acer Predator Orion 3000 PO3-640), with optional switching between PredatorSense's fan Presets. Vocabulary is in `GLOSSARY.md`.

Planning (the `wayfinder:map` issue and its tickets) and the research notes live in the private repo `filkata123/taskbar-system-temp-widget-research`; this repo is public, so keep PredatorSense reverse-engineering detail out of it. The working proof scripts are in `probe/`. Build issues are tracked here.

## Agent skills

### Issue tracker

Issues are tracked in this repo's GitHub Issues, using the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Domain docs

Single-context: `GLOSSARY.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.

## Build, test, install

- Build and test: `dotnet build TaskbarWidget.slnx`, `dotnet test TaskbarWidget.slnx`.
- Dev run: `src/TaskbarWidget/bin/Debug/net10.0-windows/TaskbarWidget.exe [--run-seconds N]`. Without admin, CPU/System show `--` and switching only works through an open PredatorSense window. Only one copy runs at a time; quit via right-click.
- Install or update: `powershell -ExecutionPolicy Bypass -File scripts/install.ps1` (publishes, then elevates). Uninstall: `scripts/uninstall.ps1`. The logon task must only ever run the Program Files copy (ADR 0002).
- Log: `C:\ProgramData\taskbar-system-temp-widget\widget.log`.
