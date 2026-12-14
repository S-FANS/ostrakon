namespace Glosowania.Domain;

// Progi wg definicji Ordynacji Wyborczej FANS (cytat, bo to od nich zależy wynik):
//
//   Simple    — "zwykła większość głosów: liczba głosów »za« jest większa od liczby głosów
//               »przeciw«, bez uwzględnienia głosów wstrzymujących się"
//               => za > 1/2 · (ważne − wstrzymujące)
//   Absolute  — "bezwzględna większość głosów: liczba głosów »za« jest większa od sumy
//               głosów »przeciw« oraz wstrzymujących się"
//               => za > 1/2 · ważne
//   TwoThirds,
//   Custom    — "większość kwalifikowana: wyższa większość głosów niż bezwzględna"
//               => za > p · ważne, p > 1/2 (dla 2/3 p = 2/3; Custom: własne p z przedziału (50%, 100%))
//
// Simple i Absolute mają ten sam UŁAMEK (1/2) — różnią się PODSTAWĄ (czy wstrzymujący
// się są w niej liczeni). To jedno rozgałęzienie żyje w VoteCounter.ObliczPodstawe.
public enum Threshold
{
    Simple,
    Absolute,
    TwoThirds,
    Custom
}

// Populacja, do której odnosi się próg bezwzględny/kwalifikowany:
//   ValidVotes — głosy ważne (domyślnie; to jest "głosy" w definicjach statutu),
//   AllCast    — wszystkie oddane karty, łącznie z nieważnymi (pustymi),
//   Eligible   — liczba uprawnionych (snapshot przy otwarciu), np. "bezwzględna
//                większość statutowego składu".
// Zwykła większość z definicji porównuje "za" z "przeciw", więc jest liczona zawsze
// od głosów ważnych bez wstrzymujących — VotingService nie pozwala połączyć jej
// z inną podstawą, żeby formularz nie sugerował czegoś, czego silnik nie zrobi.
public enum ThresholdBase
{
    ValidVotes,
    AllCast,
    Eligible
}
