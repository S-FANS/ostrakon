-- ========== TAJNOŚĆ: USUNIĘCIE UKRYTEGO ROWID ==========
-- Tabela SQLite z kluczem TEXT PRIMARY KEY i tak ma UKRYTY, rosnący licznik 'rowid'
-- nadawany w kolejności wstawiania. CastVote wstawia token_usage, ballot i
-- confirmation_code w jednej transakcji, więc N-ty wiersz każdej z tych tabel należał
-- do tego samego głosu: "SELECT rowid ..." i złączenie po pozycji odtwarzało
-- token -> treść głosu -> kod potwierdzenia. VACUUM INTO (kopie zapasowe) tę kolejność
-- zachowywał. To łamało I3/I4 mimo braku jakiejkolwiek kolumny łączącej.
--
-- WITHOUT ROWID: tabela JEST indeksem po kluczu głównym (losowym), nie ma drugiego,
-- sekwencyjnego identyfikatora. Nie zamieniaj z powrotem na zwykłą tabelę (I11).
-- Pozostałe ślady kolejności (położenie rekordów na stronach pliku, dziennik transakcji)
-- usuwa Db (journal_mode=DELETE, secure_delete) i VACUUM po zamknięciu głosowania.

CREATE TABLE token_usage_nowa (
    voting_id   TEXT NOT NULL,
    token_id    TEXT NOT NULL,
    PRIMARY KEY (voting_id, token_id)  -- jedyna ochrona przed podwójnym głosem
) WITHOUT ROWID;
INSERT INTO token_usage_nowa (voting_id, token_id) SELECT voting_id, token_id FROM token_usage;
DROP TABLE token_usage;
ALTER TABLE token_usage_nowa RENAME TO token_usage;

CREATE TABLE ballot_nowa (
    id          TEXT PRIMARY KEY,      -- UUID losowy, I3
    voting_id   TEXT NOT NULL
) WITHOUT ROWID;
INSERT INTO ballot_nowa (id, voting_id) SELECT id, voting_id FROM ballot;
DROP TABLE ballot;
ALTER TABLE ballot_nowa RENAME TO ballot;

CREATE TABLE ballot_choice_nowa (
    ballot_id   TEXT NOT NULL,
    option_id   TEXT NOT NULL,         -- stała długość, I9
    PRIMARY KEY (ballot_id, option_id)
) WITHOUT ROWID;
INSERT INTO ballot_choice_nowa (ballot_id, option_id) SELECT ballot_id, option_id FROM ballot_choice;
DROP TABLE ballot_choice;
ALTER TABLE ballot_choice_nowa RENAME TO ballot_choice;

-- Klucz (voting_id, code) jest potrzebny, bo WITHOUT ROWID wymaga klucza głównego.
-- Przy okazji gwarantuje unikalność kodu w obrębie głosowania (BallotService losuje
-- ponownie przy kolizji). Nadal BRAK powiązania z ballot.id i z tokenem.
CREATE TABLE confirmation_code_nowa (
    voting_id   TEXT NOT NULL,
    code        TEXT NOT NULL,         -- 8 znaków, publikowany po zamknięciu
    PRIMARY KEY (voting_id, code)
) WITHOUT ROWID;
INSERT INTO confirmation_code_nowa (voting_id, code) SELECT voting_id, code FROM confirmation_code;
DROP TABLE confirmation_code;
ALTER TABLE confirmation_code_nowa RENAME TO confirmation_code;

-- ========== REGUŁY LICZENIA WG ORDYNACJI FANS ==========
-- Rola opcji w liczeniu: choice|for|against|abstain (patrz Domain/Option.cs).
-- Zwykła większość wyłącza wstrzymujących się z podstawy, więc silnik musi wiedzieć,
-- która opcja to "Wstrzymuję się" — nie zgadujemy tego z etykiety.
ALTER TABLE option ADD COLUMN kind TEXT NOT NULL DEFAULT 'choice';

-- Istniejące uchwały (dokładnie 3 opcje) i listy osób: Za/Przeciw/Wstrzymuję się
-- w kolejności sort_order, tak jak je generowano.
UPDATE option
SET kind = CASE sort_order % 3 WHEN 0 THEN 'for' WHEN 1 THEN 'against' ELSE 'abstain' END
WHERE voting_id IN (
    SELECT v.id FROM voting v
    WHERE v.type = 'person_list'
       OR (v.type = 'resolution' AND (SELECT COUNT(*) FROM option o WHERE o.voting_id = v.id) = 3)
);

-- Pusta karta jest teraz ZAWSZE przyjmowana i liczona jako głos nieważny (jak
-- niewypełniona karta papierowa), a wstrzymujący się są liczeni wprost wg definicji
-- większości ze statutu — obie flagi straciły sens i tylko myliłyby audytora.
ALTER TABLE voting DROP COLUMN allow_empty;
ALTER TABLE voting DROP COLUMN abstain_counts_in_base;
