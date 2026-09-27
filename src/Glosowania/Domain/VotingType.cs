namespace Glosowania.Domain;

// Wartości muszą pasować 1:1 do kolumny voting.type (TEXT) — patrz EnumMapping.
// VoteCounter CELOWO nie przyjmuje tego typu jako wejścia: liczenie głosów jest
// identyczne dla wszystkich trzech (sekcja 7 CLAUDE.md, "jeden silnik bez
// rozgałęzień na typ"). Ten enum jest potrzebny wyłącznie przy oddawaniu głosu
// (ile opcji wolno zaznaczyć) i w CRUD-zie konfiguracji.
public enum VotingType
{
    SingleChoice,
    MultiChoice,
    Resolution,

    // Lista kandydatów/osób: każdy wiersz wpisany przez admina generuje TRZY kolejne
    // wiersze w 'option' (Za/Przeciw/Wstrzymuję się dla tej osoby, patrz PersonListOptions)
    // — dokładnie ten sam trik co Resolution, tylko powtórzony N razy w jednym
    // głosowaniu i na jednej karcie. BallotService.CastVote grupuje opcje po trójkach
    // (sort_order / 3) i wymaga DOKŁADNIE jednego zaznaczenia w każdej grupie —
    // to jedyne miejsce w projekcie, gdzie walidacja świadomie zależy od typu.
    PersonList
}
