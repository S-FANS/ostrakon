using System.Collections.Concurrent;

namespace Glosowania.Services;

// Ogranicza próby PIN-u per token_id: 5 prób/minutę, blokada na 15 minut po 10 nieudanych
// próbach łącznie (CLAUDE.md sekcja 8 — PIN to 4 cyfry, 10 000 kombinacji).
//
// Celowo NIE użyto middleware'u AddRateLimiter: partycjonowanie po wartości pola
// formularza (token_id znany dopiero po odczytaniu i zweryfikowaniu POST-a) wymagałoby
// czytania body żądania przed routingiem, co jest kruche i trudniejsze do zaudytowania
// niż ten mały, jawny licznik w pamięci procesu. Przy jednym procesie serwera i 30
// osobach to rozwiązanie jest równie skuteczne.
public sealed class LoginRateLimiter
{
    private const int LimitNaMinute = 5;
    private const int LimitDoBlokady = 10;
    private static readonly TimeSpan OknoCzasowe = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan CzasBlokady = TimeSpan.FromMinutes(15);

    private sealed class Stan
    {
        public readonly List<DateTimeOffset> Proby = [];
        public int LacznieNieudanych;
        public DateTimeOffset? ZablokowanyDo;
    }

    private readonly ConcurrentDictionary<string, Stan> _stany = new();

    public bool PozwolNaProbe(string tokenId)
    {
        var stan = _stany.GetOrAdd(tokenId, _ => new Stan());
        lock (stan)
        {
            var teraz = DateTimeOffset.UtcNow;
            if (stan.ZablokowanyDo is { } zablokowanyDo && zablokowanyDo > teraz)
                return false;

            stan.Proby.RemoveAll(p => p < teraz - OknoCzasowe);
            if (stan.Proby.Count >= LimitNaMinute)
                return false;

            stan.Proby.Add(teraz);
            return true;
        }
    }

    public void ZgloszNieudanaProbe(string tokenId)
    {
        var stan = _stany.GetOrAdd(tokenId, _ => new Stan());
        lock (stan)
        {
            stan.LacznieNieudanych++;
            if (stan.LacznieNieudanych >= LimitDoBlokady)
                stan.ZablokowanyDo = DateTimeOffset.UtcNow + CzasBlokady;
        }
    }

    public void ZgloszUdanaProbe(string tokenId) => _stany.TryRemove(tokenId, out _);
}
