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

## Funkcje

* **Górny pasek** – stan połączenia (model, port), przyciski *Połącz/Rozłącz* i *Ustawienia*.
* **Ustawienia** (zapisywane do pliku JSON):
  * *Ogólne* – język (English – domyślny, Polski, Deutsch; z flagami), motyw jasny/ciemny,
    ścieżka pliku ustawień;
  * *Komunikacja* – port (z opisem USB VID:PID, wpisywany ręcznie, automatyczne wyszukiwanie
    zasilacza `*IDN?`), prędkość i parametry łącza, timeout i przerwa między komendami.
* **Panel sterowania** – wyświetlacze V/A, moc, tryb CV/CC, nastawy (pole + suwak, Enter = ustaw),
  wyjście ON/OFF, OVP/OCP/BEEP, pamięci M1–M5 (przywołaj/zapisz). Zakres nastaw dobierany
  automatycznie z modelu (np. KA3005P → 31 V / 5,1 A).
* **Wykresy** napięcia i prądu (okno 30 s – 1 h), konfigurowalny okres odpytywania, eksport do CSV.
* **Dziennik komunikacji** z podglądem ramek TX/RX (cykliczne odpytywanie domyślnie ukryte).

## Tłumaczenia

Teksty interfejsu są w `src/KoradPanel.App/Lang/{en,pl,de}.axaml`. Pliki te są **generowane** –
tłumaczenia edytuje się w jednej tabeli w `tools/gen_lang.py`, a potem:

```bash
python3 tools/gen_lang.py
```

Nowy język: dodaj kolumnę w tabeli, kod w `Loc.Languages` (`Services/Loc.cs`) i flagę `Flag.<kod>`
w `Styles/Flags.axaml`.

## Symulator (test bez zasilacza, Linux/macOS)

```bash
python3 tools/korad_sim.py   # wypisuje ścieżkę pseudo-terminala, np. /dev/pts/3
```

Ścieżkę wpisz w aplikacji: *Ustawienia → Komunikacja → Port ręcznie → Dodaj*.
Symuluje KA3005P z obciążeniem 10 Ω (przejście CV→CC przy ograniczeniu prądu).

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
