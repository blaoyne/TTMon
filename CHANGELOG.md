# Dziennik zmian TTMon

## 1.2.0
### Dodano
- **Wartosci pod kursorem w mini okienku** - dymek z wartoscia i godzina, kreska
  i kropki na wszystkich wykresach, a liczby po lewej pokazuja te sama chwile.
### Zmieniono
- Mini okienko rysuje wykresy raz na odczyt, a nie przy kazdym odswiezeniu.

## 1.1.0
### Dodano
- **Historia wykresow na dysku** - czujniki z gwiazdka zapisuja sie co minute (min,
  maks, srednia) i wracaja po restarcie programu. Pliki dzienne w
  %APPDATA%\TTMon\history, kasowane po 30 dniach. Wylacznik: Ustawienia -> Program
  -> "Pamietaj wykresy po restarcie".
- **Zakresy 24 godz. i 7 dni** w Podgladzie. Linia to srednia, jasniejszy pas
  siega od minimum do maksimum; na osi sa godziny albo daty.

## 1.0.0
Pierwsze wydanie bez "beta": nowy wyglad z 0.23 i poprawki stabilnosci z 0.22.
### Dodano
- Siatka na wykresach w podgladzie i w mini okienku.
- Mini okienko: wypelnienie pod linia oraz maks. i min. przy kazdym wykresie,
  ciensza linia (1,5 px).

## 0.23-beta
### Nowy wyglad
- **Jedno okno glowne** ze stronami Podglad, Czujniki, Ustawienia i Info zamiast
  czterech osobnych okien.
- **Podglad ze wspolna osia czasu** (3/10/30 min): kursor na wykresie pokazuje
  wartosci wszystkich czujnikow z tej samej chwili. Kolejnosc zmienia sie
  przeciagnieciem.
- **Gwiazdka przy czujniku** zamiast okna z dwiema listami. Czujniki sa
  pogrupowane wedlug urzadzen, z zakresem min-maks.
- **Mini okienko** bez ramki (lewy klik na ikonie): przesuwane za dowolne miejsce,
  dwuklik otwiera okno glowne.
- **Ustawienia** z podgladem prawdziwej ikony na ciemnym i jasnym pasku zadan.
- Poprawne wielkosci przy skalowaniu ekranu (125%, 150%...).
- Obsluga z klawiatury.

### Zmieniono
- Ikona pokazuje jeden wybrany odczyt; wczesniej brala pierwszy wlaczony z listy
  CPU > GPU > VRM > WAN. Dotychczasowy wybor przechodzi automatycznie.
- WAN w podgladzie to zwykly wpis z gwiazdka, mozna go usunac.
- Kolor temperatur w podgladzie wynika z progow z Ustawien, nie z tego, co akurat
  widac na wykresie. Preset Klasyczny ma nowe odcienie, bez fioletu.
- Przywrocona regulacja krycia okienka (Ustawienia -> Mini okienko).

### Usunieto
- DetailsForm, SensorsForm, PinnedSensorsForm, SettingsForm, InfoForm,
  SparklineChart, ThemeHelper. Jesli pliki zostaly w folderze, mozna je skasowac;
  TTMon.csproj i tak je pomija.

## 0.22-beta
### Naprawiono - przyczyny samoczynnego znikania
- **Limit 72 h w autostarcie** - zadanie w Harmonogramie mialo domyslne "zatrzymaj,
  jesli dziala dluzej niz 3 dni" (i "zatrzymaj na baterii"). Windows ubijal TTMon
  po cichu. Zadanie tworzone jest teraz z XML bez limitow; istniejace naprawia
  sie samo przy pierwszym starcie nowej wersji.
- **Wywalka przy zmianie sieci** (VPN, Wi-Fi, wybudzenie) - LibreHardwareMonitor
  obsluguje to na wlasnym watku bez lapania wyjatkow, co konczy caly proces.
  Karty sieciowe czyta teraz wlasny kod (NicReader), modul sieciowy biblioteki
  jest wylaczony.
- **NaN/nieskonczonosc z czujnika** wywracala rysowanie wykresu i ikony.
- Blad jednego urzadzenia zabieral odczyty wszystkim pozostalym.
- Czcionki ikony mogly zostac zwolnione przez GC w trakcie uzywania.
- Mozliwe zapetlenie przylegania okna do krawedzi na styku monitorow.
- Dwie kopie TTMon naraz (autostart + reczny start) - teraz tylko jedna.
- Odczyty wstrzymane na czas uspienia i 10 s po wybudzeniu.

### Naprawiono - pozostale
- Opcja "Pokazuj przepustowosc sieci" nic nie robila - teraz dziala w tooltipie.
- Zmiana kolejnosci sensorow od razu przebudowuje otwarte okno podgladu.
- Po kreatorze pierwszego uruchomienia brakowalo wykresu WAN.
- Dwa urzadzenia z tak samo nazwanym czujnikiem mialy wspolny wykres i Min/Max.
- Taktowanie, moc, prad itd. maja jednostki (MHz, W, A...) zamiast pustego "()";
  przypiete sensory przepisuja sie same.
- Chwilowo nieobecny sensor nie znika z listy przypietych po zapisie.
- Zapis ustawien jest atomowy, uszkodzony plik zostaje jako kopia, a zle
  wartosci sa naprawiane przy wczytaniu.
- Szerokosc okna podgladu jest zapamietywana.
- Tooltip miesci 127 znakow, nie 63.
- Biblioteka sensorow nie gromadzi juz wlasnej historii z 24 h w pamieci.

### Dodano
- **Logi**: %APPDATA%\TTMon\logs\ttmon.log (Info -> Otworz logi). Po
  niespodziewanym koncu nastepny start zapisuje ostatnia czynnosc, czas dzialania i
  wpis z Dziennika zdarzen Windows, oraz pokazuje dymek. Raz na godzine: zuzycie
  uchwytow i pamieci.

## 0.21-beta
### Naprawiono
- Okno wyboru sensorow: WAN zachowuje zapisane miejsce na liscie (wczesniej
  po kazdym otwarciu wracal na pierwsza pozycje); domyslnie laduje na dole.
- **Przycinanie okna podgladu przy przesuwaniu** - odczyt sprzetu
  (LibreHardwareMonitor) szedl na watku UI i to DWUKROTNIE na kazdy tick, a
  dodatkowo kazdy wiersz podgladu odpytywal caly sprzet co sekunde. Teraz
  jeden odczyt na tick, na watku roboczym (SensorReader.ReadAll), a okna
  czytaja gotowy cache (GetAllSensors nie dotyka sprzetu).
- **Szczyty wykresow ucinane przy gornej krawedzi** - skala Y zawsze dopasowana
  do widocznych danych z marginesem; wykres rysowany w ramce z paddingiem.
  Stare probki spoza okna czasowego nie sa juz sciskane w pionowa kreske przy
  lewej krawedzi.
- **Okno Sensory nieczytelne w trybie ciemnym/jasnym** - lista rysowana
  wlasnoreczne (naglowek, zebra, zaznaczenie), kolory z trybu jasny/ciemny;
  "nie wykryto" zastapione myslnikiem, jednostki dopisane do wartosci.
- **Okno Sensory: znikajace wartosci w wierszach** - lista rysuje caly wiersz
  w jednym miejscu (DrawItem), wiec odswiezenie pojedynczego wiersza po
  najechaniu myszka nie zamalowuje juz tekstu.
- **Okno Ustawienia: elementy wychodzace poza pola** - uklad przepisany na
  TableLayoutPanel (dwie rowne kolumny, etykieta nad polem, zawijanie dlugich
  etykiet, wysokosc z zawartosci).

### Dodano
- **Podglad zmian na zywo w Ustawieniach** - kazda zmiana (czcionka, rozmiar,
  kolory, pokazywane czujniki, tryb jasny/ciemny, przylgniecie okna, progi
  gradientu, jednostka sieci...) dziala od razu w ikonie, tooltipie i
  otwartych oknach. Zmienione pola sa oznaczone kolorem i znakiem \u25CF, a nad
  przyciskami jest informacja o niezapisanych zmianach. Zapisz utrwala,
  zamkniecie okna bez zapisu przywraca poprzednie wartosci. Bez podgladu
  (stosowane dopiero po Zapisz): jezyk, ekran powitalny, logowanie, autostart.
- Przelaczenie trybu jasny/ciemny stosuje sie od razu w WSZYSTKICH otwartych
  oknach (podglad, Sensory, Info, wybor sensorow, same Ustawienia).
- Wykresy: etykiety Max / Sr. / Min i dlugosc okna czasowego, delikatne
  wypelnienie pod linia, kropka na biezacej wartosci. Wykresy w podgladzie
  wyzsze (72 px, zmniejszane automatycznie gdy sensorow jest za duzo na ekran).
- Okno Sensory: wyszukiwarka, wykres z cala historia (30 min), ciemny suwak.
- Ostrzezenie "bez admina" (tytul okien + pasek w oknie Sensory) - build Debug
  startuje bez uprawnien administratora, wiec temperatura CPU i wentylatory
  pokazuja n/a (to nie blad; Release/publish ma requireAdministrator).

## 0.20-beta
### Dodano
- Przylgniecie okna podgladu do krawedzi ekranu (Ustawienia: Brak / Lewa /
  Prawa / Gorna / Dolna).
- Jednostka predkosci sieci: MB/s albo Mb/s (Ustawienia -> Siec).

## 0.18-beta
### Dodano
- **Przezroczystość okna podgladu** - suwak (40-100%) nad przyciskiem Zamknij,
  zmiana widoczna na zywo, trwale zapamietywana (Ustawienia.DetailsOpacityPercent).
- **Kreator pierwszego uruchomienia** (SetupWizardForm) - odczytuje dostepne
  sensory i proponuje monitorowanie CPU/GPU/WAN (domyslnie zaznaczone),
  reszta (VRM/CPU FAN/CPU LOAD/siec) do wyboru. Automatycznie pinuje
  wlasciwy klucz sensora CPU/GPU (ten sam co trafia do ikony w trayu) zamiast
  zmuszac usera do zgadywania ktory z kilkunastu wpisow na liscie to "ta"
  temperatura.
- **Rozciaganie okna podgladu na szerokosc z wydluzaniem historii** (jak w
  GPU-Z) - szerszy wykres pokazuje realnie WIECEJ czasu, nie tylko rozciaga
  te same 180s na wiecej pikseli (SparklineChart.TimeWindowSeconds). Bufor
  historii wydluzony z 180s do 30 minut (HistoryBuffer.MaxRetention) zeby
  bylo co pokazac przy szerokim oknie. Wysokosc okna jest celowo
  zablokowana - rozciaganie dziala TYLKO na szerokosc.
- **Live-refresh okienka podgladu** - zmiana pinowania w oknie Sensory albo
  ustawien WAN jest teraz widoczna na zywo w okienku podgladu, bez potrzeby
  zamykania i otwierania go na nowo (DetailsForm sprawdza co sekunde czy
  zestaw pokazywanych sensorow sie zmienil).
- **Wlasny serwer WAN** - pole tekstowe w Ustawieniach -> Gradient opoznienia
  WAN (backing field WanPingHost istnial juz wczesniej, brakowalo tylko UI).

### Zmieniono (WAZNE - zmiana zachowania)
- **Okienko podgladu nie ma juz ZADNYCH sztywnych blokow CPU/GPU/VRM/FAN/
  LOAD/siec** - wylacznie WAN (bo to nie jest sensor sprzetowy) + wszystko co
  user PRZYPIAL w oknie Sensory. Powod: te same odczyty byly kontrolowane
  jednoczesnie przez ustawienia Show* (dla ikony) i mogly zostac DODATKOWO
  przypiete recznie, dajac dwa identyczne wpisy w podgladzie. Ikona w trayu
  i tooltip DZIALAJA BEZ ZMIAN (te same ustawienia Show*, ten sam priorytet
  CPU>GPU>VRM>WAN) - checkboxy w Ustawieniach -> Czujniki maja teraz w
  etykietach dopisane "(ikona)" dla jasnosci ich nowego, wezszego zakresu.
- Okno Sensory rozszerzone o sensory GPU (wczesniej tylko plyta glowna, CPU
  obciazenie i sieci) - potrzebne zeby GPU temp bylo pinowalne tak jak CPU.
- Sensory sieciowe maja teraz PREFIKS nazwy karty w kluczu (np. "Realtek
  PCIe GbE: Upload Speed (B/s)") - przy wiecej niz jednej karcie sieciowej
  obie mogly zglaszac sensor o identycznej nazwie, co kolidowalo w systemie
  pinowania (jeden plaski klucz dla obu kart, nie do odroznienia).

### Naprawiono (poprawki z zycia wersji 0.17-beta, przed tym bumpem)
- Przewijanie listy w oknie Sensory znowu resetowalo sie przy kazdym
  odswiezeniu (powrot bledu z 0.15) - tym razem przyczyna byla dodana lista
  sensorow sieciowych/CPU Load, ktora czasem zmienia liczbe wierszy miedzy
  tikami (np. sensor karty sieciowej chwilowo niedostepny), wymuszajac pelna
  przebudowe listy. Naprawione odpornie: pozycja przewijania (TopItem) jest
  teraz zapamietywana i przywracana NIEZALEZNIE od tego czy odswiezenie poszlo
  sciezka "update w miejscu" czy pelnego rebuildu.
- "Ukryj nieaktywne (wartosc 0)" migotalo - niektore sensory fluktuuja wokol
  zera miedzy odczytami (np. wentylator PWM), wiec filtrowanie po biezacej
  wartosci powodowalo ze wiersz raz byl widoczny, raz znikal. Zastapione
  jawnym, zapamietywanym wyborem usera (prawy klik na wierszu -> Ukryj/Pokaz
  ten sensor), niezaleznym od aktualnej wartosci.

## 0.17-beta
### Dodano
- **Pinowanie sensorow do okienka podgladu** - zaznacz checkbox przy dowolnym
  czujniku w oknie Sensory, zeby pokazac go tez jako wykres w okienku
  podgladu (klik lewym na ikonie). Wykresy pinowanych sensorow uzywaja
  auto-zakresu (kolor/skala liczone z faktycznie zaobserwowanego min/max),
  bo kazdy typ czujnika (V/RPM/%/C) ma inna skale.
- **Przepustowosc sieci (NIC)** - opcjonalne odczytywanie predkosci
  upload/download wybranej karty sieciowej (Ustawienia -> Siec), z wyborem
  konkretnego adaptera jesli w systemie jest wiecej niz jeden. Format
  automatycznie dobierany (B/s -> KB/s -> MB/s).
- **Obciazenie CPU** - ogolne ("CPU Total") jako nowa, stala pozycja w
  okienku podgladu. Obciazenie KAZDEGO rdzenia z osobna dostepne automatycznie
  w oknie Sensory (i pinowalne do podgladu jak kazdy inny czujnik) - okno
  Sensory rozszerzone o sensory CPU (obciazenie) i wszystkich kart sieciowych,
  nie tylko plyty glownej jak wczesniej.
- **Presety kolorow wykresow** - Klasyczny / Ocean / Ogien / Skala szarosci
  do wyboru w Ustawieniach -> Ogolne. Preset dotyczy calego gradientu naraz
  (wszystkie wykresy i ikona w trayu), nie jest to jeszcze pelny edytor
  pojedynczych kolorow gradientu.

### Naprawiono
- Okno wyboru sensorow: WAN zachowuje zapisane miejsce na liscie (wczesniej
  po kazdym otwarciu wracal na pierwsza pozycje); domyslnie laduje na dole.
- **Powazny wyciek zasobow GDI** - ikona w trayu byla regenerowana co ~2
  sekundy, a stary uchwyt native (HICON) nigdy nie byl prawidlowo zwalniany
  (Icon.Dispose() tego nie robi dla ikon z Icon.FromHandle - trzeba jawnie
  wywolac Win32 DestroyIcon). Po okolo godzinie dzialania appka padala z
  "GDI+ generic error". Naprawione przez TrayIconRenderer.ReleaseIcon().
- Ikona okien (Ustawienia/Info/Sensory/Podglad) byla dzielona miedzy
  wszystkimi oknami jako ten sam obiekt - zamkniecie jednego okna zwalnialo
  uchwyt dla wszystkich pozostalych (Form.Dispose() traktuje przypisana
  Form.Icon jako wlasna). Kazde okno dostaje teraz wlasna, niezalezna kopie
  (AppIconLoader.Load() zwraca Icon.Clone() za kazdym wywolaniem).

## 0.16-beta
- Siatka na wykresach (poziome + pionowe linie co 30s)
- Wiecej czcionek do wyboru w ikonie (Fira Code, Envy Code R, Terminess,
  MesloLGL, Hurmit - wszystkie warianty Mono)
- Naprawa tooltipa - WAN znikal po dodaniu CPU FAN (przekroczenie limitu
  63 znakow NotifyIcon.Text)
- Wieksze cyfry w trybie kolorowego tla ikony

## 0.13-beta
- Naprawa layoutu okna Sensory przy powiekszaniu (wykres nachodzil na liste)
- Naprawa resetujacego sie przewijania listy czujnikow przy kazdym odswiezeniu

## 0.12-beta
- Usuniety dwuklik otwierajacy ustawienia (zostal tylko w menu prawego klikniecia)
- Kontur wokol cyfr w ikonie (potem rozszerzony o jasne tlo i tryb kolorowego tla)
- Tryb ciemny dla wszystkich okien
- Nowe okno "Sensory" - pelna lista czujnikow plyty glownej z wykresem live
- Naprawa crasha przy duplikacie nazwy czujnika (np. "Chipset" jako napiecie
  i temperatura naraz na tej samej plycie)

## 0.11-beta
Pierwszy publiczny release.
