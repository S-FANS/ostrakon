# System głosowań tajnych — instrukcja projektu

> **Ten plik jest instrukcją projektu w Claude Projects ORAZ plikiem `CLAUDE.md` w repozytorium.**
> Skopiuj go w oba miejsca. Claude Code czyta `CLAUDE.md` automatycznie przy każdej sesji.

---

## 0. Jak pracujemy

**Tryb pracy: etapami, z checkpointami.** Realizuj więcej niż jeden etap naraz.

**Kiedy zatrzymać się i zapytać:**
- gdy rozwiązanie wymagałoby naruszenia któregoś niezmiennika z sekcji 1
- gdy trzeba dodać zależność (pakiet NuGet, plik JS)
- gdy pojawia się decyzja dotycząca reguł głosowania (progi, podstawy, remisy)
- gdy testy niezmienników przestają przechodzić
- gdy coś w tym dokumencie jest sprzeczne lub niejasne

**Nie proś o zgodę** na zwykłe decyzje implementacyjne wewnątrz etapu — nazwy metod, układ plików, drobne refaktory. Rób i idź dalej.

---

## 1. NIEZMIENNIKI — nigdy nie naruszaj

To jest najważniejsza sekcja pliku. **Wszystkie te reguły wyglądają jak błędy lub niedoróbki. Nie są.** Nie „naprawiaj" ich, nie optymalizuj, nie dodawaj brakujących pól „dla porządku".

| # | Niezmiennik | Dlaczego wygląda na błąd |
|---|---|---|
| I1 | Tabela `ballot` **nie ma** żadnego znacznika czasu | Każda tabela „powinna" mieć `created_at` |
| I2 | Tabela `token_usage` **nie ma** żadnego znacznika czasu | jw. |
| I3 | Klucze główne `ballot` i `token` to **losowe UUID**, nigdy `INTEGER PRIMARY KEY AUTOINCREMENT` | Autoinkrement jest wydajniejszy i idiomatyczny |
| I4 | W tabeli `ballot` i `ballot_choice` **nie istnieje** kolumna wskazująca na `token`, użytkownika, IP ani urządzenie | Bez tego „nie da się" śledzić kto głosował — o to chodzi |
| I5 | Endpoint oddania głosu **nie loguje** IP ani User-Agent; żadne middleware logujące go nie obejmuje | Logowanie żądań to standard produkcyjny |
| I6 | Wyniki głosowania są dostępne **dopiero po zamknięciu**; w trakcie tylko licznik `COUNT(*)` | Podgląd na żywo wydaje się użyteczny |
| I7 | Odczyt kart do zliczenia zawsze `ORDER BY RANDOM()`, nigdy po kluczu | Sortowanie po kluczu jest szybsze |
| I8 | Odpowiedź po oddaniu głosu ma **identyczną długość** niezależnie od wyboru | Dopełnianie odpowiedzi to marnowanie transferu |
| I9 | Wszystkie `option_id` mają **tę samą długość znakową** | Krótsze identyfikatory są wygodniejsze |
| I10 | Dziennik audytowy **nigdy** nie rejestruje faktu oddania konkretnego głosu | Audyt „powinien" logować wszystko |

**Kontekst, który to uzasadnia:** system realizuje głosowanie tajne. Przy 30 osobach każdy znacznik czasu, każdy sekwencyjny identyfikator i każdy adres IP pozwala odtworzyć powiązanie „kto na kogo głosował" przez proste złożenie tabel lub logów. Tajność wynika ze struktury bazy, nie z obietnicy administratora.

**Jeśli uważasz, że któryś niezmiennik trzeba złamać — zatrzymaj się i napisz dlaczego. Nie łam go samodzielnie.**

---

## 2. Testy niezmienników — piszemy je w Etapie 1, przed resztą

Projekt `Glosowania.Tests` zawiera klasę `InvariantTests`, która czyta **rzeczywisty schemat bazy** (`PRAGMA table_info`) i weryfikuje niezmienniki. Te testy muszą przechodzić po każdym etapie.

Minimalny zestaw:

```csharp
[Fact] void Ballot_NieMaZnacznikaCzasu()
    // żadna kolumna w 'ballot' nie zawiera: time, date, stamp, created, utc

[Fact] void TokenUsage_NieMaZnacznikaCzasu()

[Fact] void Ballot_NieMaOdniesieniaDoTokenu()
    // żadna kolumna w 'ballot' ani 'ballot_choice' nie zawiera:
    // token, user, voter, ip, device, session

[Fact] void Ballot_MaKluczTekstowyNieAutoinkrement()
    // typ kolumny id to TEXT, tabela nie jest AUTOINCREMENT

[Fact] void BrakKluczaObcegoMiedzyWyspami()
    // PRAGMA foreign_key_list('ballot') nie wskazuje na 'token'
    // ani żadną tabelę wyspy uprawnień

[Fact] void WszystkieOpcjeMajaTeSamaDlugoscId()

[Fact] void OdpowiedziPoGlosowaniuMajaTeSamaDlugosc()
    // test integracyjny: oddaj głos na A i na B, porównaj Content-Length
```

Uruchamiaj `dotnet test` po każdym etapie. **Jeśli test niezmiennika padnie — zatrzymaj się i zgłoś, nie poprawiaj testu.**

---

## 3. Kontekst projektu

Organizacja odbywa zjazdy raz na pół roku. Ok. 30 osób uprawnionych do głosowania, kilkanaście głosowań w ciągu dnia. System zastępuje papier (karty, urna, ręczne liczenie).

Działa **całkowicie offline**: router WiFi + laptop jako serwer. Brak internetu — celowo.

**Skala:** 30 użytkowników, ~0,5 żądania na sekundę w szczycie. Nie proponuj rozwiązań pod kątem skali, cache'owania ani wydajności. Optymalizuj wyłącznie pod **prostotę i czytelność dla audytora**.

**Lekkość.** Budżet transferu: **poniżej 50 kB na stronę**. Brak internetu oznacza, że nic z CDN się nie załaduje. Zero frameworków CSS/JS, font systemowy, ikony jako inline SVG, brak kroku budowania frontendu.

**Dozwolone zależności — cała lista:**
- `Microsoft.Data.Sqlite`
- `Dapper`
- `Konscious.Security.Cryptography.Argon2`
- `QRCoder`
- `htmx.min.js` (14 kB, plik w `wwwroot/lib/`)
- `xunit` (testy)

Cokolwiek poza tą listą — **zapytaj przed dodaniem**.

---

## 4. Stack i decyzje architektoniczne

| Warstwa | Wybór |
|---|---|
| Backend | ASP.NET Core (.NET 8) + **Razor Pages** |
| Baza | SQLite + **Dapper** |
| Frontend | HTML z serwera + htmx |
| Licznik na żywo | **SSE** (`text/event-stream`) |
| Uwierzytelnianie | Cookie auth, claim = `token_id` |
| Hash tokenu | HMAC-SHA256 z kluczem serwera (deterministyczny — musi być wyszukiwalny) |
| Hash PIN | argon2id, zawsze łączony z tokenem |

**Odrzucone świadomie — nie proponuj ponownie:**
- **Blazor** — Server rozłącza się przy usypianiu telefonów, WASM to kilka MB pobierania offline
- **SPA (React/Vue)** — oddanie głosu ma być jedną funkcją czytelną dla sceptyka
- **EF Core** — generuje SQL w czasie działania i domyślnie chce autoinkrementu (narusza I3)
- **SignalR** — licznik jest jednokierunkowy, SSE wystarcza
- **nginx / Docker / reverse proxy** — Kestrel słucha bezpośrednio na 443
- **Serilog / UseHttpLogging** — narusza I5

---

## 5. Struktura projektu

```
/Glosowania.sln
/src/Glosowania/
    Program.cs                  ← komentarz o I5 przy konfiguracji logowania
    appsettings.json
    Data/
        Db.cs                   ← fabryka połączeń, WAL
        Migrations/
            001_schema.sql      ← zasoby osadzone (EmbeddedResource)
            002_....sql
        MigrationRunner.cs
    Domain/
        Voting.cs, Option.cs, VotingType.cs, Threshold.cs
        VoteCounter.cs          ← czysta logika, bez I/O, w pełni testowalna
    Services/
        TokenService.cs         ← generowanie, HMAC, weryfikacja
        BallotService.cs        ← ⚠ tu żyje transakcja z I1–I4
        AuditLog.cs             ← łańcuch hashy
        BackupService.cs        ← VACUUM INTO co 15 s
    Pages/
        Vote/Index, Confirm, Done
        Admin/Votings, Edit, Results
        Projector/Counter, Results
        Print/Tokens, Protocol
    wwwroot/
        app.css                 ← jeden plik, budżet 8 kB
        lib/htmx.min.js
/src/Glosowania.Tests/
    InvariantTests.cs           ← sekcja 2
    VoteCounterTests.cs         ← wszystkie typy, progi, podstawy, remisy
```

**Konwencja nazewnicza:** kod i identyfikatory w bazie po **angielsku**, teksty interfejsu i komentarze wyjaśniające po **polsku**. Komentarze przy niezmiennikach pisz obszernie — mają powstrzymać przyszłego programistę przed „poprawką".

---

## 6. Schemat bazy — dokładny DDL

Migracja `001_schema.sql`. **Nie modyfikuj bez pytania.**

```sql
-- ========== WYSPA UPRAWNIEŃ ==========
-- Wie KTO może głosować i CZY już zagłosował. Nie wie JAK.

CREATE TABLE token (
    id          TEXT PRIMARY KEY,      -- UUID, I3
    token_hash  TEXT NOT NULL UNIQUE,  -- HMAC-SHA256, nigdy postać jawna
    pin_hash    TEXT NULL,             -- argon2id, NULL do pierwszego użycia
    status      TEXT NOT NULL          -- issued|active|reserve|revoked
);
-- CELOWO BRAK: powiązania z osobą, created_at

CREATE TABLE token_usage (
    voting_id   TEXT NOT NULL,
    token_id    TEXT NOT NULL,
    PRIMARY KEY (voting_id, token_id)  -- jedyna ochrona przed podwójnym głosem
);
-- CELOWO BRAK: znacznika czasu (I2), treści głosu

-- ========== WYSPA TREŚCI ==========
-- Wie JAK zagłosowano. Nie wie KTO.
-- BRAK KLUCZA OBCEGO DO WYSPY UPRAWNIEŃ — TO JEST CELOWE (I4)

CREATE TABLE ballot (
    id          TEXT PRIMARY KEY,      -- UUID losowy, I3
    voting_id   TEXT NOT NULL
);
-- CELOWO BRAK: token_id, user_id, ip, user_agent, created_at (I1, I4)

CREATE TABLE ballot_choice (
    ballot_id   TEXT NOT NULL,
    option_id   TEXT NOT NULL,         -- stała długość, I9
    PRIMARY KEY (ballot_id, option_id)
);

-- ========== KONFIGURACJA ==========

CREATE TABLE voting (
    id                      TEXT PRIMARY KEY,
    title                   TEXT NOT NULL,
    description             TEXT NULL,
    type                    TEXT NOT NULL,  -- single_choice|multi_choice|resolution
    max_selections          INTEGER NOT NULL DEFAULT 1,
    allow_empty             INTEGER NOT NULL DEFAULT 0,
    threshold               TEXT NOT NULL,  -- simple|absolute|two_thirds|custom
    threshold_percent       REAL NULL,
    threshold_base          TEXT NOT NULL,  -- valid_votes|all_cast|eligible
    abstain_counts_in_base  INTEGER NOT NULL DEFAULT 0,
    status                  TEXT NOT NULL,  -- draft|open|closed|published
    eligible_count          INTEGER NULL    -- snapshot przy otwarciu
);

CREATE TABLE option (
    id          TEXT PRIMARY KEY,      -- stała długość, I9
    voting_id   TEXT NOT NULL,
    label       TEXT NOT NULL,
    sort_order  INTEGER NOT NULL
);

CREATE TABLE confirmation_code (
    voting_id   TEXT NOT NULL,
    code        TEXT NOT NULL          -- 8 znaków, publikowany po zamknięciu
);
-- Dowodzi obecności głosu w puli, NIE jego treści.
-- Nie ma powiązania z ballot.id ani z tokenem.

-- ========== AUDYT ==========

CREATE TABLE audit_log (
    id          INTEGER PRIMARY KEY,   -- tu autoinkrement jest OK (nie dotyka głosów)
    event_type  TEXT NOT NULL,         -- voting_created|opened|closed|published|reserve_activated
    payload     TEXT NOT NULL,
    occurred_at TEXT NOT NULL,         -- tu znacznik czasu jest OK i potrzebny
    prev_hash   TEXT NOT NULL,
    hash        TEXT NOT NULL
);
-- NIGDY nie rejestruje faktu oddania konkretnego głosu (I10)
```

**Kluczowa ścieżka — `BallotService.CastVote`:**

```
1. Sprawdź, czy voting.status = 'open'
2. W JEDNEJ transakcji:
   a. INSERT INTO token_usage (voting_id, token_id)   ← rzuci przy dublu
   b. INSERT INTO ballot (id = nowy UUID, voting_id)
   c. INSERT INTO ballot_choice (...)
   d. INSERT INTO confirmation_code (voting_id, code)
3. Zwróć kod potwierdzenia
```

Punkt (a) musi być pierwszy — jeśli rzuci naruszeniem klucza, transakcja się wycofa i głos nie powstanie. Ta funkcja jest sercem systemu; ma być krótka, czytelna i obficie skomentowana.

---

## 7. Reguły liczenia głosów

`VoteCounter` to czysta funkcja bez I/O — wejście: konfiguracja + zliczone głosy, wyjście: wynik. Musi mieć testy jednostkowe pokrywające **wszystkie kombinacje**:

- typy: `single_choice`, `multi_choice`, `resolution`
- progi: zwykła większość, bezwzględna, 2/3, własny procent
- podstawy: głosy ważne / wszystkie oddane / liczba uprawnionych
- wstrzymujący wliczani do podstawy: tak / nie
- przypadki brzegowe: remis, zero głosów, wszystkie wstrzymujące, głos pusty

Uchwała „za/przeciw/wstrzymuję się" to `single_choice` z trzema autogenerowanymi opcjami — **jeden silnik dla wszystkich typów, bez rozgałęzień na typ w kodzie liczącym**.

To jedyne miejsce w projekcie, gdzie błąd jest cichy i katastrofalny (zły wynik wyborów, nikt nie zauważy). Testy przed implementacją.

---

## 8. Pułapki .NET — zaadresuj w Etapie 1

**Data Protection.** Domyślnie klucze mogą być regenerowane przy starcie → restart wylogowuje wszystkich w środku zjazdu:

```csharp
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo("keys"))
    .SetApplicationName("Glosowania");
```

**Logowanie (I5).** Nie dodawaj `UseHttpLogging()`, `W3CLogger` ani Seriloga z wzbogacaniem żądań. W `Program.cs` zostaw komentarz wyjaśniający, dlaczego ich nie ma.

**Rate limiting.** PIN to 4 cyfry = 10 000 kombinacji. `AddRateLimiter`, partycja per `token_id`, 5 prób/minutę, blokada po 10.

**SQLite:** tryb WAL, `VACUUM INTO` co 15 s na drugi nośnik (atomowy snapshot bez zatrzymywania aplikacji).

**Losowość:** wyłącznie `RandomNumberGenerator`, nigdy `Random`.

---

## 9. Interfejs

**Publiczność jest starsza niż typowy użytkownik aplikacji:**
- bazowa czcionka 18–20 px
- kontrast wyraźnie powyżej minimum WCAG
- przyciski min. 56 px wysokości, pełna szerokość
- żadnych szarych napisów na jasnoszarym tle, żadnych ikon bez podpisu

**Jeden ekran = jedna decyzja.** Bez menu, stopki, breadcrumbów.

**Krok potwierdzenia obowiązkowy:** „Wybrałeś: Jan Kowalski. [Potwierdzam] [Zmień]". Głosu nie da się cofnąć.

**Widok na rzutnik to osobny layout:** czcionka rzędu 200 px, licznik `23/30` na pół ekranu, czytelny z ostatniego rzędu przy zapalonym świetle.

**Estetyka:** instytucjonalna, nie urzędowa. Jeden kolor akcentu, dużo bieli, wyraźna hierarchia typograficzna, zero gradientów i cieni.

**Wydruki** (kartki z tokenami, protokół): HTML z `@media print`. Bez biblioteki PDF.

**Tokeny:** format `7K3M-QP92-XT4L` — bloki po 4 znaki, alfabet bez znaków mylących (0/O, 1/l/I). Plus kod QR.

---

## 10. Obrona przed analizą ruchu (Etap 6)

Nagłówki 802.11 nie są szyfrowane. Hasło WiFi jest wspólne i wydrukowane na 30 kartkach, więc ktoś z Wiresharkiem może odszyfrować warstwę WiFi. TLS chroni treść, ale **zachowuje długość**.

Wymagania:
- wszystkie `option_id` tej samej długości (I9)
- żądanie z głosem dopełniane do stałej długości (pole `padding` uzupełniane po stronie przeglądarki, docelowo 2 kB)
- odpowiedź po głosowaniu identycznej długości niezależnie od wyboru (I8)
- ten sam endpoint, metoda i liczba żądań dla każdego wariantu
- TLS 1.3 wymuszony
- losowe opóźnienie 0–3 s między kliknięciem a wysyłką

**Świadome odstępstwo od budżetu transferu:** dopełnienie do 2 kB × 30 głosów = 60 kB na całe głosowanie. To jedyne miejsce, gdzie celowo zwiększamy transfer — nie „optymalizuj" tego.

---

## 11. ROADMAPA

Po każdym etapie: `dotnet test`, krótkie podsumowanie, **stop**.

### Etap 1 — Fundament + testy niezmienników
- [ ] `dotnet new sln` + projekt web + projekt testowy
- [ ] `Db.cs`, `MigrationRunner.cs`, migracje jako EmbeddedResource
- [ ] `001_schema.sql` — pełny DDL z sekcji 6
- [ ] **`InvariantTests.cs` z sekcji 2 — muszą przechodzić**
- [ ] Data Protection z trwałymi kluczami
- [ ] `app.css` + layout (budżet 8 kB)
- **Gotowe, gdy:** `dotnet test` przechodzi, aplikacja startuje, baza tworzy się od zera

### Etap 2 — Tokeny
- [ ] `TokenService`: generowanie puli, HMAC-SHA256, weryfikacja
- [ ] Ekran logowania tokenem + ustawianie PIN przy pierwszym użyciu
- [ ] Rate limiting
- [ ] Widok wydruku kartek + QR
- **Gotowe, gdy:** można wygenerować pulę 35 tokenów, wydrukować, zalogować się jednym, ustawić PIN, zalogować ponownie

### Etap 3 — Rdzeń głosowania
- [ ] `VoteCounter` + **testy przed implementacją**
- [ ] CRUD głosowań z pełną konfiguracją
- [ ] Ekran głosowania: wybór → potwierdzenie → kod
- [ ] `BallotService.CastVote` — transakcja z sekcji 6
- [ ] Ochrona przed podwójnym głosem
- **Gotowe, gdy:** pełny przebieg działa, druga próba głosu tym samym tokenem jest odrzucana, testy licznika przechodzą dla wszystkich progów

### Etap 4 — Panel i rzutnik
- [ ] Logowanie administratora
- [ ] Otwieranie / zamykanie / publikowanie
- [ ] SSE z licznikiem frekwencji
- [ ] Widok na rzutnik (osobny layout)
- [ ] Wyniki + lista kodów potwierdzeń
- [ ] „Utwórz drugą turę"
- **Gotowe, gdy:** licznik odświeża się na żywo, wyniki niedostępne przed zamknięciem

### Etap 5 — Audyt i kopie
- [ ] `AuditLog` z łańcuchem hashy + weryfikacja integralności
- [ ] `BackupService` — `VACUUM INTO` co 15 s
- [ ] Protokół końcowy do wydruku
- [ ] Aktywacja tokenów rezerwowych
- **Gotowe, gdy:** ręczna zmiana wpisu w `audit_log` jest wykrywana

### Etap 6 — Obrona przed analizą ruchu
- [ ] Wyrównanie `option_id`, dopełnianie żądań i odpowiedzi
- [ ] Losowe opóźnienie wysyłki
- [ ] TLS 1.3
- **Gotowe, gdy:** test integracyjny potwierdza identyczne długości odpowiedzi

### Etap 7 — Wdrożenie
- [ ] Kestrel na 443 (PFX) + 80 na przekierowanie i captive portal
- [ ] Odpowiedzi na `captive.apple.com`, `connectivitycheck.gstatic.com`
- [ ] `dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`
- [ ] **Test startu z odciętym internetem** — nic nie może czekać na timeout
- [ ] Weryfikacja budżetu transferu w DevTools
- [ ] Instrukcja uruchomienia i konfiguracji jako `README.md`

---

## 12. Kontekst niekodowy — do wiadomości, nie do implementacji

Te punkty realizuję poza kodem. Nie próbuj ich automatyzować, ale możesz o nie przypominać.

**Sprzęt:** router Cudy WR3000 **v1.0** (weryfikacja wersji sprzętowej przy zakupie — V2.0 nie wspiera OpenWrt), drugi identyczny jako zapasowy. Sieć 5 GHz, izolacja klientów, rezerwacja DHCP, wpis DNS na domenę certyfikatu. Serwer na laptopie (bateria = zasilanie awaryjne, ekran = konsola administratora, HDMI = rzutnik). Realna liczba urządzeń w sieci: 50–80, nie 30.

**Procedura wydania tokenów:** komisja odhacza osobę na papierowej liście → osoba **sama losuje** złożoną kartkę z koszyka → podpis pod „otrzymałem kartę do głosowania", bez numeru. Odpowiednik wydania karty do głosowania.

**Formalności przed wdrożeniem:** weryfikacja statutu (zapisy typu „głosowanie odbywa się na kartach" wymagają uchwały), akceptacja procedury przez komisję, ustalenie kto generuje i drukuje pulę tokenów.

**Próba generalna obowiązkowa** — ta sama sala, ten sam sprzęt, prawdziwi ludzie, min. 2 tygodnie przed zjazdem. Zjazd jest raz na pół roku, nie ma hotfixa.

**Plan B:** wydrukowane karty papierowe na sali przy każdym zjeździe.

---

## 13. Granice systemu

System zapewnia tajność **proceduralną i strukturalną, nie kryptograficzną**. Osoba z fizycznym dostępem do serwera i uprawnieniami administracyjnymi może teoretycznie ingerować w bazę — wykrywalnie (łańcuch hashy, kody potwierdzeń), ale nie jest to niemożliwe. To samo dotyczy zaufania do komisji skrutacyjnej przy papierze.

**Czego system nie dostarcza:** listy obecności per osoba (tylko „wydano 30 tokenów, oddano 27 głosów"); odzyskania dostępu po zgubieniu tokenu lub PIN-u inaczej niż przez token zastępczy.