using System.Net;
using Glosowania.Pages.Print;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Glosowania.Tests;

public sealed class ElectionProtocolTests : IClassFixture<GlosowaniaTestFactory>
{
    private readonly GlosowaniaTestFactory _factory;

    public ElectionProtocolTests(GlosowaniaTestFactory factory) => _factory = factory;

    [Theory]
    [InlineData(0, "głosów")]
    [InlineData(1, "głos")]
    [InlineData(2, "głosy")]
    [InlineData(4, "głosy")]
    [InlineData(5, "głosów")]
    [InlineData(12, "głosów")]
    [InlineData(14, "głosów")]
    [InlineData(22, "głosy")]
    [InlineData(25, "głosów")]
    [InlineData(112, "głosów")]
    public void OdmianaSlowaGlos(int liczba, string oczekiwane) =>
        Assert.Equal(oczekiwane, ElectionProtocolModel.Glosow(liczba));

    [Fact]
    public async Task ProtokolWymagaZalogowaniaAdministratora()
    {
        using var klient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var odpowiedz = await klient.GetAsync("/Print/ElectionProtocol/dowolne-id");

        Assert.Equal(HttpStatusCode.Redirect, odpowiedz.StatusCode);
        Assert.Contains("/Admin/Login", odpowiedz.Headers.Location!.ToString());
    }
}
