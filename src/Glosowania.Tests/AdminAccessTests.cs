using System.Net;
using Glosowania.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Glosowania.Tests;

// Panel administratora i wydruki tokenów są dostępne wyłącznie z samego serwera
// (Program.cs, "Admin:TylkoZTegoKomputera"). Z WiFi — 404, jakby ich nie było.
public sealed class AdminAccessTests : IClassFixture<GlosowaniaTestFactory>
{
    private readonly GlosowaniaTestFactory _factory;

    public AdminAccessTests(GlosowaniaTestFactory factory) => _factory = factory;

    private async Task<HttpResponseMessage> Pobierz(string sciezka, string? adresKlienta)
    {
        using var klient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var zadanie = new HttpRequestMessage(HttpMethod.Get, sciezka);
        if (adresKlienta is not null)
            zadanie.Headers.Add(GlosowaniaTestFactory.NaglowekAdresuKlienta, adresKlienta);
        return await klient.SendAsync(zadanie);
    }

    [Theory]
    [InlineData("/Admin/Login")]
    [InlineData("/Admin/Votings")]
    [InlineData("/Print/Tokens")]
    [InlineData("/Print/ElectionProtocol/dowolne-id")]
    public async Task ZSieciWiFiPanelJestNiewidoczny(string sciezka)
    {
        var odpowiedz = await Pobierz(sciezka, "192.168.8.57");

        Assert.Equal(HttpStatusCode.NotFound, odpowiedz.StatusCode);
    }

    [Fact]
    public async Task ZTegoKomputeraLogowanieAdministratoraDziala()
    {
        var odpowiedz = await Pobierz("/Admin/Login", adresKlienta: null); // domyślnie pętla zwrotna

        Assert.Equal(HttpStatusCode.OK, odpowiedz.StatusCode);
    }

    [Fact]
    public async Task ZSieciWiFiGlosowanieDziala()
    {
        var odpowiedz = await Pobierz("/Index", "192.168.8.57");

        Assert.Equal(HttpStatusCode.OK, odpowiedz.StatusCode);
    }

    [Fact]
    public void FormularzGenerowaniaPuliDzialaTylkoRaz()
    {
        var formularze = new JednorazoweFormularze();
        var id = formularze.Wydaj();

        Assert.True(formularze.Zuzyj(id));
        Assert.False(formularze.Zuzyj(id));   // podwójne kliknięcie / ponowne wysłanie
        Assert.False(formularze.Zuzyj(null));
        Assert.False(formularze.Zuzyj("zmyslony"));
    }
}
