-- ========== WYSPA UPRAWNIEŃ ==========
-- Wie KTO może głosować i CZY już zagłosował. Nie wie JAK.

CREATE TABLE token (
    id          TEXT PRIMARY KEY,      -- UUID, I3
    token_hash  TEXT NOT NULL UNIQUE,  -- HMAC-SHA256, nigdy postać jawna
    pin_hash    TEXT NULL,             -- argon2id, NULL do pierwszego użycia
    status      TEXT NOT NULL          -- issued|active|reserve|revoked
);
-- CELOWO BRAK: powiązania z osobą, created_at.
-- Nie dopisuj tych kolumn "dla porządku" — patrz CLAUDE.md sekcja 1, niezmienniki I1/I4.

CREATE TABLE token_usage (
    voting_id   TEXT NOT NULL,
    token_id    TEXT NOT NULL,
    PRIMARY KEY (voting_id, token_id)  -- jedyna ochrona przed podwójnym głosem
);
-- CELOWO BRAK: znacznika czasu (I2), treści głosu.

-- ========== WYSPA TREŚCI ==========
-- Wie JAK zagłosowano. Nie wie KTO.
-- BRAK KLUCZA OBCEGO DO WYSPY UPRAWNIEŃ — TO JEST CELOWE (I4).
-- Złożenie 'ballot' z 'token'/'token_usage' po żadnej kolumnie nie jest możliwe.

CREATE TABLE ballot (
    id          TEXT PRIMARY KEY,      -- UUID losowy, I3 — nigdy AUTOINCREMENT
    voting_id   TEXT NOT NULL
);
-- CELOWO BRAK: token_id, user_id, ip, user_agent, created_at (I1, I4).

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
-- NIGDY nie rejestruje faktu oddania konkretnego głosu (I10).
