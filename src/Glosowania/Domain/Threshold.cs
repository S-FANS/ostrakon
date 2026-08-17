namespace Glosowania.Domain;

// Próg określa WYMAGANY UŁAMEK głosów (patrz VoteCounter.WymaganyUlamek).
// Simple i Absolute dają dziś ten sam ułamek (0,5) — różnica między "zwykłą"
// a "bezwzględną" większością w praktyce sprowadza się do tego, jaką ThresholdBase
// admin wybierze obok (valid_votes dla zwykłej, eligible dla bezwzględnej), a te
// dwa pola są w schemacie CELOWO niezależne. Nie łącz ich w jedno ani nie dodawaj
// gałęzi Simple/Absolute w VoteCounter — to byłoby rozgałęzienie bez pokrycia w danych.
public enum Threshold
{
    Simple,
    Absolute,
    TwoThirds,
    Custom
}

// Populacja, do której odnosi się próg. AbstainCountsInBase (na Voting) ma znaczenie
// WYŁĄCZNIE dla ValidVotes — AllCast i Eligible już z definicji obejmują wstrzymujących
// (pustych kart), więc flaga jest tam bez efektu. Patrz VoteCounter.ObliczPodstawe.
public enum ThresholdBase
{
    ValidVotes,
    AllCast,
    Eligible
}
