# TTMon

Pelna historia zmian: [CHANGELOG.md](CHANGELOG.md)

## Zrzuty ekranu

![Podglad](docs/screenshots/overview.png)

| Czujniki | Ustawienia (jasny motyw) | Mini okienko |
|---|---|---|
| ![Czujniki](docs/screenshots/sensors-page.png) | ![Ustawienia](docs/screenshots/settings-page.png) | ![Mini okienko](docs/screenshots/widget.png) |

Zrzuty z danych przykladowych.

## Budowa
```
dotnet restore
dotnet build
```
Wymaga skonfigurowanego zrodla NuGet (`dotnet nuget add source https://api.nuget.org/v3/index.json --name nuget.org`,
jesli `dotnet nuget list source` pokazuje pusto).

## Uruchomienie
**Release** wymaga uprawnien administratora (app.release.manifest, requireAdministrator) -
LibreHardwareMonitorLib potrzebuje ich do odczytu rejestrow sprzetowych.

**Debug** (F5/Debug Run w VS Code) dziala BEZ administratora (app.debug.manifest,
asInvoker) - sensory CPU/GPU pokaza wtedy "n/a", to oczekiwane. Powod: debugger
uruchamia proces przez CreateProcess, ktore NIE honoruje requireAdministrator w
manifescie (dziala to tylko przez ShellExecute - dwuklik w Eksploratorze, cmd.exe) -
bez tego rozdzielenia F5 konczyloby sie cichym bledem ERROR_ELEVATION_REQUIRED
zamiast faktycznego uruchomienia appki, zmuszajac do recznego dwuklikania .exe i
generujac problemy z zablokowanym plikiem przy kolejnym buildzie. Zeby sprawdzic
prawdziwe odczyty sensorow, zbuduj Release (`dotnet build -c Release`) i uruchom
.exe recznie (Uruchom jako administrator) - lub uruchom cale VS Code jako
administrator, wtedy F5 tez dziala z podniesionymi uprawnieniami od razu.

## Obsluga
- **Lewy klik na ikonie** pokazuje i chowa mini okienko. **Prawy klik** otwiera menu,
  a w nim okno glowne.
- **Mini okienko**: przesuwa sie chwytajac gdziekolwiek, szerokosc zmienia sie za
  boczne krawedzie (szerzej = dluzsza historia, do 30 min), dwuklik otwiera okno
  glowne, prawy klik daje menu.
- **Okno glowne** ma cztery strony (Ctrl+1 do Ctrl+4, Esc zamyka):
  - *Podglad*: jeden pas na czujnik, wspolna os czasu: 3/10/30 min, 24 godz. albo 7 dni. Kursor na
    dowolnym wykresie pokazuje wartosci wszystkich czujnikow z tej samej chwili.
    Kolejnosc zmienia sie przeciagajac pas za nazwe.
  - *Czujniki*: wszystko, co zglasza komputer, pogrupowane wedlug urzadzen, z
    zakresem z 30 min i wyszukiwarka. Gwiazdka (albo dwuklik, spacja) dodaje do
    podgladu, prawy klik ukrywa.
  - *Ustawienia*: zmiany dzialaja od razu, Zapisz je utrwala, zamkniecie okna bez
    zapisu cofa. Zmienione opcje maja kropke.
  - *Info*: wersja, sprzet, folder z logami.
- **Ikona** pokazuje jeden wybrany odczyt (CPU, GPU, VRM albo WAN), dymek nad nia
  dowolny zestaw.
- **Kolor** oznacza wartosc: od niebieskiego (chlodno) do czerwonego (goraco).
  Progi dla temperatur i WAN ustawia sie w Ustawieniach, procenty licza sie od
  0 do 100, pozostale czujniki wedlug wartosci widocznych na wykresie.
- **Historia wykresow** (domyslnie wlaczona): czujniki z gwiazdka, jedna probka na
  minute, %APPDATA%\TTMon\history. Pliki starsze niz 30 dni kasuja sie same.
- **Plik CSV** (domyslnie wylaczony): %APPDATA%\TTMon\readings.csv, srednik jako
  separator, otwiera sie w Excelu. Rosnie bez ograniczen.

## Budowa kodu
- `AppModel` - wspolny stan (ustawienia, ostatni odczyt, historia) i zdarzenia
- `TrayApplicationContext` - ikona, timer odczytow, otwieranie okien
- `HistoryBuffer` (pelne probki, 30 min), `HistoryStore` (minutowe, na dysku)
- `SensorReader`, `NicReader`, `WanMonitor` - pomiary (watek roboczy)
- `MainForm`, `OverviewPage`, `SensorsPage`, `SettingsPage`, `WidgetForm` - okna
- `Ui`, `Controls`, `ChartPainter` - kolory motywow, kontrolki, wykresy
- `AppLog`, `SessionGuard` - log i wykrywanie niespodziewanego konca

## WAZNE ograniczenie: rozmiar ikony w trayu
Fizycznego rozmiaru slotu ikony w trayu NIE da sie zwiekszyc z poziomu aplikacji -
to systemowe ograniczenie Windows, wspolne dla wszystkich aplikacji. "Rozmiar" w
ustawieniach reguluje wiec ile miejsca W OBREBIE tego stalego kwadratu zajmuje
tekst (TrayIconRenderer.cs, z auto-kurczeniem czcionki gdy trzeba).

## Autostart - dlaczego przez Harmonogram Zadan a nie rejestr Run
Zwykly klucz rejestru `HKCU\...\Run` uruchamia program bez podniesionych uprawnien -
poniewaz nasz manifest wymaga administratora, Windows pytalby o zgode UAC PRZY
KAZDYM logowaniu. Zadanie w Harmonogramie z `/RL HIGHEST`, utworzone raz (kiedy
appka juz dziala jako administrator), startuje podniesione bez ponownego pytania.
AutostartManager.cs woła `schtasks.exe` - jesli z jakiegos powodu nie zadziala
(brak uprawnien, zablokowane przez polityke grupowa), ustawienia pokaza komunikat
zamiast cichej porazki.

Samo-naprawa sciezki: przy KAZDYM starcie appki, jesli autostart jest wlaczony,
zadanie jest cicho odswiezane na biezaca sciezke .exe (TrayApplicationContext.cs).
Bez tego przeniesienie/przeinstalowanie programu w innym miejscu zostawialoby
zadanie wskazujace na martwy, stary plik - wygladajace na wlaczone w ustawieniach
(bo zadanie istnieje), ale realnie nic nie uruchamiajace przy logowaniu.

## Instalator (Inno Setup)
W folderze `installer/TTMon.iss` jest gotowy skrypt dla Inno Setup (darmowy,
najpopularniejszy do tego typu aplikacji: https://jrsoftware.org/isdl.php, aktualnie
wersja 7.x). Skrocona instrukcja (pelna w naglowku pliku .iss):
1. `dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true`
2. Zainstaluj Inno Setup, otworz `installer/TTMon.iss`, Compile (Ctrl+F9)
3. Wynik: `installer/Output/TTMon_Setup.exe` - gotowy instalator z odinstalowywaniem,
   skrotem w Menu Start i opcjonalnym skrotem na pulpicie
NIE zostalo to przetestowane na zywo (Inno Setup to Windows-owe GUI, nie mam jak go
tu uruchomic) - jesli sciezka `dotnet publish` wyjdzie inna niz zakladana w skrypcie,
popraw `Source:` w sekcji `[Files]`.

## Podpisywanie .exe (self-signed)
Skrypt: `scripts\sign-exe.ps1`. Uzycie:
```
dotnet build -c Release
.\scripts\sign-exe.ps1 -CertPath "C:\sciezka\do\certyfikatu.pfx"
```
Skrypt sam znajdzie `signtool.exe` (Windows SDK) i zapyta o haslo do `.pfx`
interaktywnie (bezpieczniej niz podawanie w linii komend).

**UCZCIWE ZASTRZEZENIE co samopodpisany certyfikat NAPRAWDE daje:**
- U CIEBIE, po dodaniu certyfikatu do "Zaufane osoby trzecie"/"Zaufani
  wydawcy" (`certmgr.msc` -> Trusted Publishers -> Import), Windows przestanie
  pokazywac ostrzezenie "Nieznany wydawca" przy uruchamianiu
- U KAZDEGO INNEGO usera (jesli bedziesz dystrybuowac .exe/instalator dalej)
  ostrzezenie SmartScreen/UAC "Nieznany wydawca" ZOSTANIE - ich system nie ma
  powodu ufac Twojemu prywatnemu certyfikatowi. Usuniecie tego ostrzezenia u
  wszystkich wymaga prawdziwego certyfikatu od zaufanego CA (patrz rozmowa -
  ~215-320$/rok + token sprzetowy od 2026)
- Podpis potwierdza za to integralnosc (plik nie zostal zmieniony po podpisaniu)
  i jest jednym z sygnalow, ktore antywirusy biora pod uwage przy ocenie
  ryzyka - moze pomoc z fałszywymi alarmami, ale tego nie gwarantuje


- Nazwa/tagline/autor: `AppInfo.cs` (AppName, Tagline, Author)
- Obrazek splash/Info: `Resources/splash.jpg` - osadzony w binarce przy buildzie
  (EmbeddedResource w .csproj), nie kopiowany jako osobny plik obok .exe
- Ikona pliku .exe (widoczna w Eksploratorze/Alt+Tab, INNA niz generowana w locie
  ikona trayu): `Resources/app.ico`, wygenerowana z wycinka splash.jpg (krag
  kabli). Podmien plik i sciezke `<ApplicationIcon>` w .csproj, zeby zmienic
- Czcionki Dosis/JetBrains Mono: juz dostarczone (`Resources/Dosis.ttf`,
  `Resources/JetBrainsMono-Bold.ttf`), osadzone w binarce przy buildzie przez
  warunkowy `EmbeddedResource` w `.csproj` (`Condition="Exists(...)"` - jesli
  ktos usunie plik, build i tak przejdzie, wybor tej czcionki cicho wroci do
  Segoe UI, patrz EmbeddedFontLoader.cs)

## Gdy TTMon sam sie zamknie

Logi sa w `%APPDATA%\TTMon\logs\ttmon.log` (okno Info -> **Otworz logi**). Po
niespodziewanym koncu nastepny start dopisuje tam, co program robil w ostatniej
chwili, jak dlugo dzialal i co na ten temat zapisal Dziennik zdarzen Windows.
