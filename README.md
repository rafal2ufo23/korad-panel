# KORAD Panel

Wieloplatformowa (Windows / Linux / macOS) aplikacja do sterowania zasilaczami laboratoryjnymi
KORAD serii KA/KD (KA3005P, KD3005P i klony: Tenma, Velleman, RND…) — zamiennik oryginalnego
programu producenta.

Technologia: **.NET 10 + Avalonia UI 12** (MVVM, CommunityToolkit.Mvvm) — odpowiednik WPF
użytego w Syn3Updater, ale działający także poza Windows.

## Struktura

```
src/KoradPanel.Core   – biblioteka: porty szeregowe, transport i protokół KORAD
  Serial/             – lista portów (opisy USB VID:PID), ustawienia łącza, transport
  Protocol/           – komendy (VSET/ISET/VOUT/IOUT/OUT/STATUS…), dekodowanie STATUS, wykrywanie
src/KoradPanel.App    – aplikacja Avalonia (widoki, view-modele, zapis ustawień)
docs/                 – specyfikacja protokołu (KA Series Remote Control Syntax V2.0)
```

## Uruchomienie

```bash
dotnet run --project src/KoradPanel.App
```

## Publikacja (samodzielny plik wykonywalny)

```bash
dotnet publish src/KoradPanel.App -c Release -r win-x64   --self-contained -p:PublishSingleFile=true
dotnet publish src/KoradPanel.App -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true
dotnet publish src/KoradPanel.App -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true
```

## Uwagi o protokole

* Łącze: 9600 bd, 8N1, bez kontroli przepływu (domyślne w aplikacji).
* Komendy nie mają znaku końca linii — koniec odpowiedzi wykrywany jest ciszą na łączu,
  a między komendami musi być przerwa (parametr „Przerwa [ms]”, domyślnie 50 ms).
* `STATUS?` zwraca jeden bajt binarny (w dzienniku pokazywany także jako HEX).

## Linux

Dostęp do portu wymaga członkostwa w grupie `dialout`:

```bash
sudo usermod -aG dialout $USER
```

Ustawienia zapisywane są w `~/.config/KoradPanel/settings.json`
(Windows: `%APPDATA%\KoradPanel`, macOS: `~/Library/Application Support/KoradPanel`).
