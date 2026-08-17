using System.Net;
using Glosowania.Domain;
using Glosowania.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Glosowania.Tests;

// I8 (CLAUDE.md sekcja 10) — dokładnie test z przykładu w sekcji 2: "oddaj głos na A
// i na B, porównaj Content-Length". Prawdziwy test integracyjny przez HTTP
// (WebApplicationFactory), bo to jedyny sposób sprawdzić to, co faktycznie widziałby
// ktoś podsłuchujący zaszyfrowany ruch — długość odpowiedzi, nie jej treść.
public sealed class VoteResponseLengthTests : IClassFixture<GlosowaniaTestFactory>
{
    private readonly GlosowaniaTestFactory _factory;

    public VoteResponseLengthTests(GlosowaniaTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task OdpowiedziPoGlosowaniuNaRozneOpcjeMajaTeSamaDlugosc()
    {
        using var scope = _factory.Services.CreateScope();
        var votingService = scope.ServiceProvider.GetRequiredService<VotingService>();
        var tokenService = scope.ServiceProvider.GetRequiredService<TokenService>();

        var votingId = votingService.CreateDraft(
            "Test I8", null, VotingType.SingleChoice, 1, false,
            Threshold.Simple, null, ThresholdBase.ValidVotes, false, ["Za", "Przeciw"]);
        votingService.Open(votingId);
        var opcje = votingService.Get(votingId)!.Value.Options;

        var tokenA = tokenService.GenerateTokenPool(1)[0];
        var tokenB = tokenService.GenerateTokenPool(1)[0];

        using var klientA = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var klientB = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var odpowiedzA = await ZaglosujPrzezHttp(klientA, tokenA.RawToken, votingId, opcje[0].Id);
        var odpowiedzB = await ZaglosujPrzezHttp(klientB, tokenB.RawToken, votingId, opcje[1].Id);

        Assert.Equal(HttpStatusCode.Redirect, odpowiedzA.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, odpowiedzB.StatusCode);

        Assert.Equal(odpowiedzA.Content.Headers.ContentLength, odpowiedzB.Content.Headers.ContentLength);
        Assert.Equal(odpowiedzA.Headers.Location!.ToString().Length, odpowiedzB.Headers.Location!.ToString().Length);
    }

    private static async Task<HttpResponseMessage> ZaglosujPrzezHttp(
        HttpClient klient, string rawToken, string votingId, string optionId)
    {
        // 1. Logowanie tokenem (pierwsze użycie -> od razu ustawiamy PIN).
        var strona = await klient.GetAsync("/Index");
        var csrf1 = WyciagnijCsrf(await strona.Content.ReadAsStringAsync());
        var poSzukaniu = await klient.PostAsync("/Index?handler=Szukaj",
            Formularz(("Token", rawToken), ("__RequestVerificationToken", csrf1)));
        var csrf2 = WyciagnijCsrf(await poSzukaniu.Content.ReadAsStringAsync());
        await klient.PostAsync("/Index?handler=UstawPin", Formularz(
            ("Token", rawToken), ("Pin", "1234"), ("PinPotwierdzenie", "1234"),
            ("__RequestVerificationToken", csrf2)));

        // 2. Karta do głosowania — świeży antiforgery token do kroku potwierdzenia.
        var karta = await klient.GetAsync($"/Vote/Index?votingId={votingId}");
        var csrf3 = WyciagnijCsrf(await karta.Content.ReadAsStringAsync());

        var potwierdzenie = await klient.PostAsync("/Vote/Confirm", Formularz(
            ("VotingId", votingId), ("Wybor", optionId), ("__RequestVerificationToken", csrf3)));
        var csrf4 = WyciagnijCsrf(await potwierdzenie.Content.ReadAsStringAsync());

        // 3. Faktyczne oddanie głosu — TO jest żądanie, które porównujemy.
        return await klient.PostAsync("/Vote/Confirm?handler=Potwierdz", Formularz(
            ("VotingId", votingId), ("Wybor", optionId), ("__RequestVerificationToken", csrf4)));
    }

    private static FormUrlEncodedContent Formularz(params (string Klucz, string Wartosc)[] pola) =>
        new(pola.Select(p => new KeyValuePair<string, string>(p.Klucz, p.Wartosc)));

    private static string WyciagnijCsrf(string html)
    {
        const string znacznik = "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"";
        var start = html.IndexOf(znacznik, StringComparison.Ordinal) + znacznik.Length;
        var koniec = html.IndexOf('"', start);
        return html[start..koniec];
    }
}
