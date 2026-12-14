namespace Glosowania.Domain;

// Wartości muszą pasować 1:1 do kolumny voting.type (TEXT) — patrz EnumMapping.
// VoteCounter CELOWO nie przyjmuje tego typu jako wejścia: liczenie głosów jest
// identyczne dla wszystkich typów (sekcja 7 CLAUDE.md, "jeden silnik bez rozgałęzień
// na typ") — silnik widzi tylko rolę opcji (OptionKind) i pytanie (grupę). Typ decyduje
// wyłącznie o tym, JAKIE opcje VotingService wygeneruje i jak wygląda karta.
public enum VotingType
{
    // Zwykły wybór spośród wpisanych opcji (kandydaci, warianty); opcjonalnie z dodatkową
    // opcją "Wstrzymuję się".
    SingleChoice,
    MultiChoice,

    // Uchwała: trzy autogenerowane opcje Za / Przeciw / Wstrzymuję się (sekcja 7).
    Resolution,

    // Lista kandydatów/osób: każda wpisana osoba generuje TRZY kolejne wiersze w 'option'
    // (Za/Przeciw/Wstrzymuję się dla tej osoby, patrz PersonListOptions) — dokładnie ten
    // sam trik co Resolution, tylko powtórzony N razy na jednej karcie. Grupowanie po
    // trójkach: KartaGlosowania.Grupa.
    PersonList,

    // Wybory do organu (Prezydium, Komisja Rewizyjna, ...): karta identyczna jak PersonList
    // (trójki Za/Przeciw/Wstrzymuję się na osobę). max_selections = liczba mandatów = limit
    // "Za" na karcie. Liczenie: zwykła większość jako filtr, potem ranking mandatów —
    // patrz SeatElection i VoteCounter.Ranking.
    SeatElection
}

public static class VotingTypeExtensions
{
    // Typy, w których każda osoba to osobne pytanie Za / Przeciw / Wstrzymuję się.
    public static bool MaKarteOsob(this VotingType typ) =>
        typ is VotingType.PersonList or VotingType.SeatElection;
}
