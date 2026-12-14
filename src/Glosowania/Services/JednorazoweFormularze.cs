using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Glosowania.Services;

// Jednorazowe identyfikatory formularzy dla operacji, których przypadkowe powtórzenie
// jest szkodliwe — przede wszystkim generowania puli tokenów. Podwójne kliknięcie
// "Generuj" albo "odśwież i wyślij ponownie" w przeglądarce tworzyło drugą pulę, której
// nikt nie widział (na ekranie zostaje tylko odpowiedź na ostatnie żądanie): tokeny
// "issued" bez kartek, zawyżające liczbę uprawnionych przy progu od uprawnionych.
//
// Identyfikator wydajemy przy wyświetleniu formularza i zużywamy przy pierwszym wysłaniu;
// drugie wysłanie tego samego formularza jest odrzucane. Trzymane w pamięci procesu —
// po restarcie serwera wystarczy odświeżyć stronę.
public sealed class JednorazoweFormularze
{
    private readonly ConcurrentDictionary<string, byte> _wydane = new();

    public string Wydaj()
    {
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        _wydane[id] = 0;
        return id;
    }

    public bool Zuzyj(string? id) => id is not null && _wydane.TryRemove(id, out _);
}
