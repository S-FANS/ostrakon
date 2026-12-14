using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Glosowania.Domain;
using Glosowania.Pages.Print;
using Glosowania.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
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

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    [Fact]
    public void ProtokolDocxZawieraLiczbyZSystemuIWpisyKomisji()
    {
        using var testDb = new TestDb();
        var votingService = new VotingService(testDb.Db, testDb.AuditLog);
        var ballotService = new BallotService(testDb.Db);
        var votingId = votingService.CreateDraft(
            "Uchwała w sprawie <budżetu> & planu", null, VotingType.Resolution, 1,
            Threshold.Simple, null, ThresholdBase.ValidVotes, []);
        votingService.Open(votingId);
        var opcje = votingService.Get(votingId)!.Value.Options;
        foreach (string?[] wybor in new[] { ["Za"], ["Za"], ["Przeciw"], Array.Empty<string?>() })
        {
            var id = wybor.Select(e => opcje.Single(o => o.Label == e).Id).ToArray();
            Assert.Equal(CastVoteResult.Sukces, ballotService.CastVote(votingId, testDb.NowyToken(), id).Result);
        }
        votingService.Close(votingId);

        var model = new ElectionProtocolModel(new ResultsService(testDb.Db, votingService), new SettingsService(testDb.Db))
        {
            PageContext = new PageContext { HttpContext = new DefaultHttpContext() },
            Numer = "7",
            Rok = "2026",
            Rozstrzygniecie = "wybrany(a)",
            Osoba = "Jan Kowalski"
        };

        var plik = Assert.IsType<FileContentResult>(model.OnGetDocx(votingId));

        Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", plik.ContentType);
        Assert.Equal("Protokół wyborczy 7-2026.docx", plik.FileDownloadName);

        using var zip = new ZipArchive(new MemoryStream(plik.FileContents));
        foreach (var wpis in new[] { "[Content_Types].xml", "_rels/.rels", "word/_rels/document.xml.rels", "word/styles.xml" })
            Assert.NotNull(zip.GetEntry(wpis));
        using var strumien = zip.GetEntry("word/document.xml")!.Open();
        var dokument = XDocument.Load(strumien);

        // Tekst akapitów, z tabulatorem i twardymi spacjami sprowadzonymi do zwykłej spacji.
        var akapity = dokument.Descendants(W + "p")
            .Select(p => Regex.Replace(string.Concat(p.Descendants().Select(e =>
                e.Name == W + "t" ? e.Value : e.Name == W + "tab" ? " " : "")).Replace(' ', ' '), @"\s+", " ").Trim())
            .ToList();

        Assert.Contains("PROTOKÓŁ WYBORCZY 7/2026", akapity);
        Assert.Contains("Uchwała w sprawie <budżetu> & planu", akapity);
        Assert.Contains("c) Liczba głosów oddanych i zarejestrowanych w systemie: 4", akapity);
        Assert.Contains("d) Liczba głosów WAŻNYCH: 3", akapity);
        Assert.Contains("e) Liczba głosów NIEWAŻNYCH: 1", akapity);
        Assert.Contains("a) Za – 2 głosy", akapity);
        Assert.Contains("b) Przeciw – 1 głos", akapity);
        Assert.Contains(akapity, a => a.Contains("Jan Kowalski"));

        // "Niepotrzebne skreślić": wybrany wariant zostaje, pozostałe przekreślone.
        var skreslone = dokument.Descendants(W + "r")
            .Where(r => r.Element(W + "rPr")?.Element(W + "strike") is not null)
            .Select(r => r.Element(W + "t")!.Value)
            .ToList();
        Assert.Equal(["odwołany(a)", "wskazany(a)"], skreslone);
    }
}
