namespace Glosowania.Tests;

// Przebieg głosowania przez HTTP dokładnie tak, jak robi to przeglądarka: logowanie
// tokenem (pierwsze użycie -> ustawienie PIN-u), pobranie karty, jedno żądanie z głosem.
// Krok potwierdzenia dzieje się w przeglądarce (JS), więc nie ma tu osobnego żądania.
public static class GlosowanieHttp
{
    public static async Task ZalogujAsync(HttpClient klient, string rawToken)
    {
        var strona = await klient.GetAsync("/Index");
        var csrf1 = WyciagnijCsrf(await strona.Content.ReadAsStringAsync());
        var poSzukaniu = await klient.PostAsync("/Index?handler=Szukaj",
            Formularz([("Token", rawToken), ("__RequestVerificationToken", csrf1)]));
        var csrf2 = WyciagnijCsrf(await poSzukaniu.Content.ReadAsStringAsync());
        await klient.PostAsync("/Index?handler=UstawPin", Formularz(
            [("Token", rawToken), ("Pin", "1234"), ("PinPotwierdzenie", "1234"), ("__RequestVerificationToken", csrf2)]));
    }

    // Zwraca odpowiedź na żądanie z głosem — to ją widzi podsłuchujący (I8).
    public static async Task<HttpResponseMessage> ZaglosujAsync(
        HttpClient klient, string votingId, IEnumerable<(string Klucz, string Wartosc)> wybory)
    {
        var karta = await klient.GetAsync($"/Vote/Index?votingId={votingId}");
        var csrf = WyciagnijCsrf(await karta.Content.ReadAsStringAsync());

        var pola = wybory.Prepend(("VotingId", votingId)).Append(("__RequestVerificationToken", csrf));
        return await klient.PostAsync("/Vote/Index?handler=Glosuj", Formularz(pola));
    }

    public static FormUrlEncodedContent Formularz(IEnumerable<(string Klucz, string Wartosc)> pola) =>
        new(pola.Select(p => new KeyValuePair<string, string>(p.Klucz, p.Wartosc)));

    public static string WyciagnijCsrf(string html)
    {
        const string znacznik = "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"";
        var start = html.IndexOf(znacznik, StringComparison.Ordinal) + znacznik.Length;
        var koniec = html.IndexOf('"', start);
        return html[start..koniec];
    }
}
