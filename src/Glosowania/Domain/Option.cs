namespace Glosowania.Domain;

public sealed record Option(string Id, string VotingId, string Label, int SortOrder, OptionKind Kind);

// Rola opcji w liczeniu głosów (kolumna option.kind). Statut FANS definiuje większości
// przez głosy "za", "przeciw" i "wstrzymujące się" — silnik liczący (VoteCounter) MUSI
// wiedzieć, która opcja jest którą, a nie zgadywać po etykiecie ("Wstrzymuję się" może
// zostać przez admina wpisane z literówką, po angielsku albo inaczej odmienione).
//
// Choice  — zwykła opcja (kandydat, wariant) w głosowaniu jedno-/wielokrotnego wyboru;
//           oceniana jak "za" dla tej opcji.
// For     — "Za" w uchwale / przy osobie z listy.
// Against — "Przeciw"; NIE jest oceniana jako "przeszła/nie przeszła".
// Abstain — "Wstrzymuję się"; NIE jest oceniana, a przy zwykłej większości jest
//           wyłączana z podstawy (statut: "bez uwzględnienia głosów wstrzymujących się").
public enum OptionKind
{
    Choice,
    For,
    Against,
    Abstain
}
