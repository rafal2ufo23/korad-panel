# KORAD Panel

Cross-platform (Windows / Linux) application for controlling KORAD KA/KD series
laboratory power supplies — a replacement
for the manufacturer's original software.

![KORAD Panel – light theme](docs/images/screenshot-light.png)

<details>
<summary>Dark theme</summary>

![KORAD Panel – dark theme](docs/images/screenshot-dark.png)

</details>

Technology: **.NET 10 + Avalonia UI 12** (MVVM, CommunityToolkit.Mvvm) — the cross-platform
counterpart of the WPF stack used by Syn3Updater.

## Structure

```
src/KoradPanel.Core   – library: serial ports, KORAD transport and protocol
  Serial/             – port enumeration (USB VID:PID descriptions), line settings, transport
  Protocol/           – commands (VSET/ISET/VOUT/IOUT/OUT/STATUS…), STATUS decoding, detection
src/KoradPanel.App    – Avalonia application (views, view models, settings persistence)
docs/                 – protocol specification (KA Series Remote Control Syntax V2.0)
tools/                – power supply simulator, translation generator
```

## Running

```bash
dotnet run --project src/KoradPanel.App
```

## Publishing (self-contained executable)

```bash
dotnet publish src/KoradPanel.App -c Release -r win-x64   --self-contained -p:PublishSingleFile=true
dotnet publish src/KoradPanel.App -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true
```

## Features

* **Top bar** – connection state (model, port), *Connect/Disconnect* and *Settings* buttons.
* **Settings** (stored in a JSON file):
  * *General* – language (English – default, Polski, Deutsch; with flags), light/dark theme,
    live setpoint changes (voltage/current sent immediately on every change, no *Set* buttons),
    settings file location;
  * *Communication* – port (with USB VID:PID description, manual entry, automatic power supply
    detection via `*IDN?`), baud rate and line parameters, timeout and delay between commands.
* **Control panel** – setpoint and reading displays for voltage and current, power, CV/CC mode,
  setpoints (slider + input field, Enter = set), output ON/OFF, OVP/OCP/BEEP, memories M1–M5
  (recall/save). The setpoint range is derived from the model (e.g. KA3005P → 31 V / 5.1 A).
* **Chart** – voltage (left scale) and current (right scale) on one plot, constant-current (CC)
  periods highlighted, time window 30 s – 1 h, configurable polling period, CSV export.
* **Programmed test** (*Program* button at the right end of the top bar) – list of steps (voltage, current, time) run
  in table order and repeated 1–100 times; steps can be disabled with a check box (greyed out) and
  reordered by dragging the ≡ handle, the running step is highlighted green. *Start* sets the first
  step and switches the output on, *Stop* or the end of the program switches it off. Programs are
  saved to / opened from `*.kprog` files (JSON); *Clear* deletes all steps after a confirmation and
  unsaved changes are offered for saving when the application closes.
* **Communication log** with TX/RX frame view (cyclic polling hidden by default).
* Numbers always use a dot as the decimal separator, regardless of the OS regional settings.

## Translations

UI strings live in `src/KoradPanel.App/Lang/{en,pl,de}.axaml`. These files are **generated** –
translations are edited in a single table in `tools/gen_lang.py`, then:

```bash
python3 tools/gen_lang.py
```

New language: add a column to the table, the code to `Loc.Languages` (`Services/Loc.cs`) and a
`Flag.<code>` flag to `Styles/Flags.axaml`.

## Simulator (testing without a power supply, Linux)

```bash
python3 tools/korad_sim.py   # prints the pseudo-terminal path, e.g. /dev/pts/3
```

Enter the path in the application: *Settings → Communication → Manual port → Add*.
It simulates a KA3005P with a 10 Ω load (CV→CC transition when the current is limited).

## Protocol notes

* Link: 9600 bd, 8N1, no flow control (application defaults).
* Commands have no line terminator — the end of a reply is detected by silence on the line,
  so after a command without a reply (setting values, ON/OFF) there must be a pause before the
  next one (the "Delay [ms]" parameter, 50 ms by default). After a query the reply itself marks
  the end of the command, so queries follow each other without a pause.
  Replies with a known length (numbers: 5 characters, `STATUS?`: 1 byte) are complete as soon as
  they arrive; only replies of unknown length (`*IDN?`) wait for silence on the line.
* `STATUS?` returns a single binary byte (also shown as HEX in the log).

## Linux

Access to the serial port requires membership in the `dialout` group:

```bash
sudo usermod -aG dialout $USER
```

Settings are stored in `~/.config/KoradPanel/settings.json`
(Windows: `%APPDATA%\KoradPanel`).

## License

Copyright (C) 2026 Rafał Kucharski

This program is free software: you can redistribute it and/or modify it under the terms of the
GNU General Public License as published by the Free Software Foundation, either version 3 of the
License, or (at your option) any later version. See [LICENSE](LICENSE) for the full text.
