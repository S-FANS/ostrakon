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
   rezerwową (`reserve`), wydrukuj kartki.
3. `/Admin/Edit` — utwórz głosowanie, `/Admin/Votings` — otwórz je.
4. Osoba głosująca loguje się tokenem na `/Index`, ustawia PIN przy
   pierwszym użyciu.

## Wdrożenie produkcyjne (Etap 7)

Publikacja jako pojedynczy plik self-contained:

```
dotnet publish src/Glosowania -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

Powstaje `publish/Glosowania.exe` + kilka nieuniknionych plików natywnych
(`e_sqlite3.dll`) i konfiguracyjnych obok — to normalne, `PublishSingleFile`
nie potrafi zapakować bibliotek natywnych.

### Certyfikat i porty

`appsettings.Production.json` konfiguruje Kestrel na porcie 443 (HTTPS,
TLS 1.3 wymuszony) i 80 (przekierowanie + captive portal). **Prawdziwy
certyfikat `.pfx` nie jest częścią repozytorium** (`.gitignore`) — umieść go
w `publish/certs/glosowania.pfx` (albo zmień ścieżkę przez zmienną
środowiskową `Kestrel__Endpoints__Https__Certificate__Path`). Hasło do
certyfikatu podawaj WYŁĄCZNIE przez zmienną środowiskową
`Kestrel__Endpoints__Https__Certificate__Password` przy starcie — nigdy w
pliku appsettings.

Bez poprawnego certyfikatu aplikacja **odmawia startu** w środowisku innym
niż `Development` — to celowe (lepiej głośny błąd startu niż ciche
serwowanie po samym HTTP na sali).

### Kopie zapasowe

`Backup:Path` w `appsettings.json` wskazuje, gdzie `BackupService` co 15 s
robi atomowy snapshot bazy (`VACUUM INTO`). Przy realnym wdrożeniu ustaw tę
ścieżkę na **drugim fizycznym nośniku** (nie ten sam dysk co
`ConnectionStrings:Glosowania`).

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
