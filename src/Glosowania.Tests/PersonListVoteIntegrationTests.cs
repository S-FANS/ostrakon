using Glosowania.Domain;
using Glosowania.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Glosowania.Tests;

// Test integracyjny nowego typu VotingType.PersonList: sprawdza, że indeksowane pola
// formularza "Wybor[0]"/"Wybor[1]" (jedno indeksowane pole na kandydata, żeby radiobuttony
// każdej osoby tworzyły w przeglądarce OSOBNĄ grupę wykluczających się wyborów) trafiają
// przez ASP.NET Core model binding do właściwych pozycji [BindProperty] List<string> Wybor
// w ConfirmModel. Testy jednostkowe BallotService (BallotServiceTests) operują już na
// zbindowanej liście — to jedyne miejsce, które sprawdza samo wiązanie surowego formularza HTTP.
public sealed class PersonListVoteIntegrationTests : IClassFixture<GlosowaniaTestFactory>
{
    private readonly GlosowaniaTestFactory _factory;

    public PersonListVoteIntegrationTests(GlosowaniaTestFactory factory) => _factory = factory;

    [Fact]
    public async Task IndeksowaneFormularzoweWyboryTrafiajaDoWlasciwegoKandydata()
    {
        using var scope = _factory.Services.CreateScope();
        var votingService = scope.ServiceProvider.GetRequiredService<VotingService>();
        var tokenService = scope.ServiceProvider.GetRequiredService<TokenService>();
        var resultsService = scope.ServiceProvider.GetRequiredService<ResultsService>();

        var etykiety = new List<string>();
        foreach (var kandydat in new[] { "Jan Kowalski", "Anna Nowak" })
            for (var i = 0; i < PersonListOptions.Captions.Length; i++)
                etykiety.Add(PersonListOptions.BudujEtykiete(kandydat, i));

        var votingId = votingService.CreateDraft(
            "Poparcie", null, VotingType.PersonList, 2, false,
            Threshold.Simple, null, ThresholdBase.ValidVotes, false, etykiety);
        votingService.Open(votingId);
        // [Jan-Za, Jan-Przeciw, Jan-Wstrzym, Anna-Za, Anna-Przeciw, Anna-Wstrzym]
        var opcje = votingService.Get(votingId)!.Value.Options;

        var token = tokenService.GenerateTokenPool(1)[0];
        using var klient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Jan: Przeciw (grupa 0, indeks opcji 1), Anna: Za (grupa 1, indeks opcji 3).
        await ZaglosujPrzezHttp(klient, token.RawToken, votingId, [("Wybor[0]", opcje[1].Id), ("Wybor[1]", opcje[3].Id)]);

        votingService.Close(votingId);
        var wyniki = resultsService.Policz(votingId)!;
        var glosyPerOpcja = wyniki.Wynik.Options.ToDictionary(o => o.OptionId, o => o.Votes);

        Assert.Equal(0, glosyPerOpcja[opcje[0].Id]); // Jan: Za
        Assert.Equal(1, glosyPerOpcja[opcje[1].Id]); // Jan: Przeciw
        Assert.Equal(0, glosyPerOpcja[opcje[2].Id]); // Jan: Wstrzymuję się
        Assert.Equal(1, glosyPerOpcja[opcje[3].Id]); // Anna: Za
        Assert.Equal(0, glosyPerOpcja[opcje[4].Id]); // Anna: Przeciw
        Assert.Equal(0, glosyPerOpcja[opcje[5].Id]); // Anna: Wstrzymuję się
    }

    private static async Task ZaglosujPrzezHttp(
        HttpClient klient, string rawToken, string votingId, (string Klucz, string Wartosc)[] wybory)
    {
        var strona = await klient.GetAsync("/Index");
        var csrf1 = WyciagnijCsrf(await strona.Content.ReadAsStringAsync());
        var poSzukaniu = await klient.PostAsync("/Index?handler=Szukaj",
            Formularz([("Token", rawToken), ("__RequestVerificationToken", csrf1)]));
        var csrf2 = WyciagnijCsrf(await poSzukaniu.Content.ReadAsStringAsync());
        await klient.PostAsync("/Index?handler=UstawPin", Formularz(
            [("Token", rawToken), ("Pin", "1234"), ("PinPotwierdzenie", "1234"),
            ("__RequestVerificationToken", csrf2)]));

        var karta = await klient.GetAsync($"/Vote/Index?votingId={votingId}");
        var csrf3 = WyciagnijCsrf(await karta.Content.ReadAsStringAsync());

        var poleWyboru = wybory.Prepend(("VotingId", votingId)).Append(("__RequestVerificationToken", csrf3)).ToArray();
        var potwierdzenie = await klient.PostAsync("/Vote/Confirm", Formularz(poleWyboru));
        var csrf4 = WyciagnijCsrf(await potwierdzenie.Content.ReadAsStringAsync());

        var poleWyboruFinalne = wybory.Prepend(("VotingId", votingId)).Append(("__RequestVerificationToken", csrf4)).ToArray();
        var wynik = await klient.PostAsync("/Vote/Confirm?handler=Potwierdz", Formularz(poleWyboruFinalne));
        Assert.Equal(System.Net.HttpStatusCode.Redirect, wynik.StatusCode);
    }

    private static FormUrlEncodedContent Formularz(IEnumerable<(string Klucz, string Wartosc)> pola) =>
        new(pola.Select(p => new KeyValuePair<string, string>(p.Klucz, p.Wartosc)));

    private static string WyciagnijCsrf(string html)
    {
        const string znacznik = "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"";
        var start = html.IndexOf(znacznik, StringComparison.Ordinal) + znacznik.Length;
        var koniec = html.IndexOf('"', start);
        return html[start..koniec];
    }
}
