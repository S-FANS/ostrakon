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
// Porównujemy też głos pusty (nieważny) i długość nagłówków, które niosą kod
// potwierdzenia (Location, Set-Cookie z TempData).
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
            "Test I8", null, VotingType.Resolution, 1,
            Threshold.Simple, null, ThresholdBase.ValidVotes, []);
        votingService.Open(votingId);
        var opcje = votingService.Get(votingId)!.Value.Options;

        // Za, Wstrzymuję się (najdłuższa etykieta) i karta pusta.
        List<(string Klucz, string Wartosc)[]> warianty =
        [
            [("Wybor", opcje[0].Id)],
            [("Wybor", opcje[2].Id)],
            []
        ];

        var odpowiedzi = new List<HttpResponseMessage>();
        foreach (var wybor in warianty)
        {
            var token = tokenService.GenerateTokenPool(1)[0];
            using var klient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            await GlosowanieHttp.ZalogujAsync(klient, token.RawToken);
            odpowiedzi.Add(await GlosowanieHttp.ZaglosujAsync(klient, votingId, wybor));
        }

        Assert.All(odpowiedzi, o => Assert.Equal(HttpStatusCode.Redirect, o.StatusCode));
        Assert.Single(odpowiedzi.Select(o => o.Content.Headers.ContentLength).Distinct());
        Assert.Single(odpowiedzi.Select(o => o.Headers.Location!.ToString()).Distinct());
        Assert.Single(odpowiedzi.Select(o => string.Join("\n", o.Headers.GetValues("Set-Cookie")).Length).Distinct());
    }
}
