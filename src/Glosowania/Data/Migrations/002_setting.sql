-- ========== USTAWIENIA ZJAZDU ==========
-- Dane stałe dla całego zjazdu, wpisywane raz przez administratora i podstawiane
-- jako wartości domyślne do protokołu wyborczego: miasto, skład Komisji Skrutacyjnej.
--
-- Tabela klucz–wartość, bo to kilka luźnych pól tekstowych, a nie encja.
-- Nie ma żadnego związku z wyspą uprawnień ani wyspą treści (I4) — nie wie nic
-- o tokenach, głosach ani o tym, kto i kiedy głosował.
CREATE TABLE setting (
    key     TEXT PRIMARY KEY,
    value   TEXT NOT NULL
);
