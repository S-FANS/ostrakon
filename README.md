# System głosowań tajnych

Offline'owy system do głosowań tajnych na zjazdach (ok. 30 osób uprawnionych,
kilkanaście głosowań dziennie). Działa na jednym laptopie w izolowanej sieci WiFi,
bez internetu. Pełne uzasadnienie decyzji projektowych i niezmienniki — patrz
[`CLAUDE.md`](CLAUDE.md).

## Wymagania

- .NET 10 SDK (do budowania) — `dotnet --version`
- Windows (produkcyjnie: `win-x64`, self-contained)

## Uruchomienie w trybie deweloperskim

```
dotnet run --project src/Glosowania
```

Aplikacja tworzy bazę SQLite (`App_Data/glosowania.db`) i katalog kluczy
(`keys/`) od zera przy pierwszym starcie. Domyślnie nasłuchuje po HTTP na
porcie z `launchSettings.json` — w dev cookies nie wymagają HTTPS.

Testy:

```
dotnet test
```

## Pierwsze kroki po starcie

1. Wejdź na `/Admin/Login` i ustaw hasło administratora (jednorazowo,
   trzymane jako hash argon2id w `keys/admin-password.hash`).
2. `/Print/Tokens` — wygeneruj pulę tokenów (`issued`) i osobno pulę
   rezerwową (`reserve`), wydrukuj kartki. Kartki, które nie zostaną
   wydane (nadwyżka puli), anuluj w `/Admin/Tokens` — inaczej zawyżają
   liczbę uprawnionych przy progu liczonym od uprawnionych.
   Adres strony oraz nazwę i hasło WiFi drukowane na każdej kartce
   (QR na kartce łączy telefon z tą siecią WiFi) ustawiasz w sekcji `Kartka` w pliku `appsettings.Local.json` obok `appsettings.json`
   (plik jest poza gitem — nie wpisuj hasła WiFi do `appsettings.json`) — **przed** generowaniem
   puli (surowych tokenów nie da się później wydrukować ponownie).
3. `/Admin/Edit` — utwórz głosowanie, `/Admin/Votings` — otwórz je.
4. Osoba głosująca loguje się tokenem na `/Index`, ustawia PIN przy
   pierwszym użyciu.

**Panel administratora (`/Admin/*`) i wydruki (`/Print/*`) działają tylko
z samego serwera** — z telefonów w sieci WiFi zwracają 404. Wchodź na nie
z przeglądarki na laptopie (przez `localhost` albo przez domenę
certyfikatu). Jeśli komisja potrzebuje panelu na drugim komputerze, ustaw
`"Admin": { "TylkoZTegoKomputera": false }` w `appsettings.json`.

### Tokeny: anulowanie

`/Admin/Tokens` pozwala anulować pojedynczy token (wpisując go z kartki)
albo całą pulę. Obie operacje wymagają przepisania słowa potwierdzenia
(`ANULUJ` / `ANULUJ WSZYSTKIE` + liczba tokenów), żeby nie dało się ich
wykonać przypadkowym kliknięciem. Anulowania całej puli nie da się
wykonać, gdy trwa głosowanie. Formularz generowania puli działa
jednorazowo — podwójne kliknięcie nie tworzy drugiej, niewidocznej puli.

## Wdrożenie produkcyjne (Etap 7)

Publikacja jako pojedynczy plik self-contained:

```
dotnet publish src/Glosowania -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

Powstaje `publish/Glosowania.exe` + kilka nieuniknionych plików natywnych
(`e_sqlite3.dll`) i konfiguracyjnych obok — to normalne, `PublishSingleFile`
nie potrafi zapakować bibliotek natywnych.

### Certyfikat i porty

`Program.cs` (`ConfigureKestrel`) w każdym środowisku, także `Development`,
nasłuchuje na porcie 443 (HTTPS, TLS 1.3 wymuszony) i 80 (przekierowanie + captive
portal). **Prawdziwy certyfikat `.pfx` nie jest częścią repozytorium**
(`.gitignore`) — umieść go w `C:\certs\glosowanie.fans.org.pl.pfx` (albo zmień
ścieżkę: `Certyfikat:Sciezka` w `appsettings.Production.json` lub zmienna
środowiskowa `Certyfikat__Sciezka`). Hasło do certyfikatu podawaj WYŁĄCZNIE
przez zmienną środowiskową `Certyfikat__Haslo` przy starcie — nigdy w pliku
appsettings.

Bez poprawnego certyfikatu aplikacja **odmawia startu** (również przy
`dotnet run` w `Development`) — to celowe (lepiej głośny błąd startu niż ciche
serwowanie po samym HTTP na sali).

### Kopie zapasowe

`Backup:Path` w `appsettings.json` wskazuje, gdzie `BackupService` co 15 s
robi atomowy snapshot bazy (`VACUUM INTO`). Przy realnym wdrożeniu ustaw tę
ścieżkę na **drugim fizycznym nośniku** (nie ten sam dysk co
`ConnectionStrings:Glosowania`). Kopia powstaje w pliku `.tmp` i dopiero
gotowa zastępuje poprzednią — nieudana kopia nie kasuje ostatniej dobrej.

Baza działa w trybie `journal_mode=DELETE` (nie WAL) i jest przepisywana
(`VACUUM`) po zamknięciu każdego głosowania — patrz niezmiennik I11 w
`CLAUDE.md`. Nie przełączaj jej na WAL.

### Captive portal

Serwer odpowiada na typowe adresy sprawdzane przez telefony/laptopy po
podłączeniu do WiFi (`/generate_204`, `/hotspot-detect.html`,
`/connecttest.txt` itd.), żeby nie pokazywały "Zaloguj się do sieci". To
wymaga też, żeby **router przekierowywał DNS** domen
`captive.apple.com`, `connectivitycheck.gstatic.com`,
`www.msftconnecttest.com`, `detectportal.firefox.com` na adres tego serwera
— konfiguracja sieci, nie tej aplikacji.

### Rzeczy poza kodem

Sekcja 12 [`CLAUDE.md`](CLAUDE.md) — sprzęt (router, rezerwowy router),
procedura wydania tokenów, formalności statutowe, **obowiązkowa próba
generalna** na tej samej sali i sprzęcie co najmniej 2 tygodnie przed
zjazdem. Zjazd jest raz na pół roku — nie ma hotfixa.

## Struktura

```
src/Glosowania/          — aplikacja (ASP.NET Core Razor Pages)
src/Glosowania.Tests/    — testy (xUnit)
CLAUDE.md                — pełna instrukcja projektu, niezmienniki, roadmapa
```
