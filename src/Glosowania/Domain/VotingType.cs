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
    Resolution
}
