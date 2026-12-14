-- Typ "wybory do Prezydium" uogólniony do "wybory do organu" (Prezydium, Komisja
-- Rewizyjna, ...): liczba mandatów nie jest już stałą 4, tylko wartością voting.max_selections
-- wpisywaną przy tworzeniu głosowania. Istniejące głosowania tego typu miały tam już 4
-- (albo mniej, gdy kandydatów było mniej), więc wystarczy zmiana nazwy typu.
UPDATE voting SET type = 'seat_election' WHERE type = 'presidium_election';
