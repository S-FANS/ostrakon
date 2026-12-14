namespace Glosowania.Domain;

// Wybory do organu (VotingType.SeatElection) — Prezydium (4 mandaty), Komisja Rewizyjna
// (3 mandaty) i inne. Karta jak lista osób: przy każdym kandydacie Za / Przeciw /
// Wstrzymuję się, domyślnie zaznaczone "Wstrzymuję się".
//
// Liczba mandatów jest wpisywana przy tworzeniu głosowania i zapisywana w
// voting.max_selections — ta sama liczba jest limitem "Za" na karcie (0..N razy "za",
// przy pozostałych "Przeciw" albo "Wstrzymuję się"; KartaGlosowania.Ocen). Ustalone
// z operatorem: jedna liczba, bo "ile można zaznaczyć za" = "ile jest mandatów".
//
// Wynik: spośród kandydatów ze zwykłą większością (za > przeciw) mandaty dostają ci
// z największą liczbą głosów "za" (VoteCounter.Ranking).
public static class SeatElection
{
    // Liczba mandatów do obsadzenia rankingiem; null = zwykłe głosowanie progowe.
    public static int? SeatsFor(Voting voting) =>
        voting.Type == VotingType.SeatElection ? voting.MaxSelections : null;
}
