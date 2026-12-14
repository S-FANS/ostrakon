using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Glosowania.Pages.Print;

// Protokół wyborczy jako dokument Worda (.docx), który komisja może dalej edytować.
// Treść i kolejność punktów odpowiada wersji HTML (ElectionProtocol.cshtml) — zmieniając
// jedno, zmień drugie.
//
// Bez biblioteki (CLAUDE.md sekcja 3 — lista zależności jest zamknięta): .docx to archiwum
// ZIP z kilkoma plikami XML (Office Open XML, ECMA-376). Składamy minimalny zestaw —
// typy zawartości, relacje, style i treść — wbudowanymi ZipArchive i XDocument.
// XDocument sam escapuje tekst wpisany przez komisję (np. "<" czy "&" w tytule).
//
// Numeracja punktów ("1.", "a)") to zwykły tekst z wiszącym wcięciem, nie lista Worda —
// komisja może ją dowolnie poprawić bez walki z autonumerowaniem. Pola do wpisania to
// tekst z kropkowanym podkreśleniem, dopełniony twardymi spacjami, żeby puste pole było
// widoczne i dało się w nie pisać.
internal static class ElectionProtocolDocx
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private const int Cm = 567;            // twipy (1/20 pt) na centymetr
    private const int Wciecie = 369;       // 0,65 cm — jak w wersji HTML
    private const char Nbsp = ' ';

    private const int PoleKrotkie = 24;    // długość pustego pola w twardych spacjach
    private const int PoleDlugie = 50;

    public static byte[] Utworz(ElectionProtocolModel m)
    {
        var w = m.Wyniki ?? throw new InvalidOperationException("Protokół wymaga zamkniętego głosowania.");
        string Albo(string? wartosc) => string.IsNullOrWhiteSpace(wartosc) ? "……" : wartosc;

        var tresc = new List<XElement>
        {
            // ---- Tytuł ----
            P(Pp(jc: "center", po: 200), R($"PROTOKÓŁ WYBORCZY {Albo(m.Numer)}/{Albo(m.Rok)}", gruby: true, kolor: "2F5496")),
            P(Pp(jc: "center", po: 200), R("KOMISJI SKRUTACYJNEJ", gruby: true)),
            P(Pp(jc: "center", po: 200), R("FORUM AKADEMII NAUK STOSOWANYCH", gruby: true)),
            P(Pp(jc: "center", po: 520), R("PARLAMENTU STUDENTÓW RZECZYPOSPOLITEJ POLSKIEJ", gruby: true)),

            // ---- Wstęp ----
            P(Pp(jc: "both", po: 280, linia: 432),
                R("Sporządzony dnia "), Pole(m.DataSlownie, PoleKrotkie),
                R(" w "), Pole(m.Miasto, PoleDlugie),
                R(" podczas Zjazdu Rady Delegatów Forum Akademii Nauk Stosowanych.")),

            // ---- 1. Przedmiot ----
            Punkt(1, [R("Przedmiot głosowania: ", gruby: true),
                .. Skresl(ElectionProtocolModel.Przedmioty, m.Przedmiot, gruby: true),
                R(string.IsNullOrEmpty(m.Przedmiot) ? " (niepotrzebne skreślić):" : ":", gruby: true)]),
            P(Pp(lewe: Wciecie, po: 240), Pole(m.OpisPrzedmiotu, PoleDlugie)),

            // ---- 2. Tryb — system realizuje wyłącznie głosowanie tajne, zaznaczone na stałe ----
            Punkt(2, [R("Tryb głosowania (zaznaczyć właściwe):", gruby: true)]),
            P(Pp(lewe: Wciecie, po: 80), R("[X]", kolor: "943634"), R(" Głosowanie tajne")),
            P(Pp(lewe: Wciecie, po: 240), R("[   ]", kolor: "943634"), R(" Głosowanie jawne")),

            // ---- 3. Skład komisji ----
            Punkt(3, [R("Skład Komisji Skrutacyjnej:", gruby: true)]),
        };

        var litera = 'a';
        tresc.Add(Podpunkt(litera++, [R("Przewodniczący Komisji: "), Pole(m.Przewodniczacy, PoleDlugie)]));
        foreach (var czlonek in m.Czlonkowie.Take(ElectionProtocolModel.LiczbaCzlonkow))
            tresc.Add(Podpunkt(litera++, [R("Członek Komisji: "), Pole(czlonek, PoleDlugie)]));

        // ---- 4. Kworum ----
        tresc.Add(Punkt(4, [R("Ustalenia dotyczące kworum i ważności głosowania:", gruby: true)]));
        litera = 'a';
        foreach (var (opis, liczba) in new (string, int?)[]
        {
            ("Liczba Delegatów uprawnionych do głosowania: ", w.Voting.EligibleCount),
            ("Liczba unikalnych dostępów do systemu: ", m.WydaneKarty),
            ("Liczba głosów oddanych i zarejestrowanych w systemie: ", w.TotalBallotsCast),
            ("Liczba głosów WAŻNYCH: ", w.ValidBallotsCast),
            ("Liczba głosów NIEWAŻNYCH: ", w.InvalidBallotsCast),
        })
            tresc.Add(Podpunkt(litera++, [R(opis), Pole(liczba?.ToString(), 12, wyrownanie: 4)]));

        // ---- 5. Wyniki — jak we wzorze, od nowej strony ----
        tresc.Add(Punkt(5, [R("Wyniki głosowania:", gruby: true)], nowaStrona: true));
        tresc.Add(P(Pp(lewe: Wciecie, po: 160),
            R("(Wpisać nazwiska kandydatów, nazwy uczelni/samorządów lub opcje: ZA, PRZECIW, WSTRZYMUJĘ SIĘ oraz liczbę głosów)", rozmiar: 20)));
        litera = 'a';
        foreach (var opcja in w.Options)
        {
            var glosy = w.Wynik.Options.Single(o => o.OptionId == opcja.Id).Votes;
            tresc.Add(Podpunkt(litera++,
                [Pole(opcja.Label, PoleDlugie), R(" – "), Pole(glosy.ToString(), 12, wyrownanie: 4), R(" " + ElectionProtocolModel.Glosow(glosy))]));
        }

        // ---- 6. Konkluzja ----
        tresc.Add(Punkt(6, [R("Konkluzja Komisji Skrutacyjnej:", gruby: true)]));
        tresc.Add(P(Pp(lewe: Wciecie, linia: 456),
            [R("Komisja stwierdza, że w wyniku powyższego głosowania, na "),
             .. Skresl(ElectionProtocolModel.RodzajeFunkcji, m.RodzajFunkcji),
             R(string.IsNullOrEmpty(m.RodzajFunkcji) ? " (niepotrzebne skreślić) " : " "),
             Pole(m.NazwaFunkcji, PoleDlugie)]));
        tresc.Add(P(Pp(lewe: Wciecie, linia: 456),
            [R("został(a) "),
             .. Skresl(ElectionProtocolModel.Rozstrzygniecia, m.Rozstrzygniecie),
             R(string.IsNullOrEmpty(m.Osoba) ? " (wpisać imię i nazwisko lub nazwę uczelni/samorządu): " : ": "),
             Pole(m.Osoba, PoleDlugie)]));
        tresc.Add(P(Pp(lewe: Wciecie), R("uzyskując wymaganą większość głosów.")));

        // ---- Podpisy — trzymane razem na jednej stronie ----
        tresc.Add(P(Pp(przed: (int)(3.5 * Cm), po: 280, razem: true), R("Podpisy członków Komisji:", gruby: true)));
        var podpisow = ElectionProtocolModel.LiczbaCzlonkow + 1;
        for (var i = 1; i <= podpisow; i++)
            tresc.Add(P(Pp(lewe: 340, po: 320, razem: i < podpisow), R($"{i}.   "), Pole(null, 36)));

        tresc.Add(new XElement(W + "sectPr",
            new XElement(W + "pgSz", A("w", 11906), A("h", 16838)),   // A4
            new XElement(W + "pgMar", A("top", 2 * Cm), A("right", (int)(2.3 * Cm)), A("bottom", 2 * Cm),
                A("left", (int)(2.3 * Cm)), A("header", 709), A("footer", 709), A("gutter", 0))));

        var dokument = new XDocument(new XElement(W + "document",
            new XAttribute(XNamespace.Xmlns + "w", W),
            new XElement(W + "body", tresc)));

        return Spakuj(dokument);
    }

    // ---------- Klocki WordprocessingML ----------

    private static XAttribute A(string nazwa, object wartosc) => new(W + nazwa, wartosc);

    private static XElement P(XElement wlasciwosci, params IEnumerable<XElement> przebiegi) =>
        new(W + "p", wlasciwosci, przebiegi);

    // Właściwości akapitu. Kolejność elementów jest narzucona przez schemat — Word
    // potrafi odrzucić plik z elementami w złej kolejności.
    private static XElement Pp(string? jc = null, int? lewe = null, int? wiszace = null,
        int? przed = null, int? po = null, int? linia = null, bool nowaStrona = false, bool razem = false)
    {
        var pPr = new XElement(W + "pPr");
        if (razem) pPr.Add(new XElement(W + "keepNext"));
        if (nowaStrona) pPr.Add(new XElement(W + "pageBreakBefore"));
        if (przed is not null || po is not null || linia is not null)
            pPr.Add(new XElement(W + "spacing",
                przed is null ? null : A("before", przed),
                po is null ? null : A("after", po),
                linia is null ? null : A("line", linia),
                linia is null ? null : A("lineRule", "auto")));
        if (lewe is not null)
            pPr.Add(new XElement(W + "ind", A("left", lewe), wiszace is null ? null : A("hanging", wiszace)));
        if (jc is not null) pPr.Add(new XElement(W + "jc", A("val", jc)));
        return pPr;
    }

    private static XElement R(string tekst, bool gruby = false, bool skreslony = false,
        string? kolor = null, int? rozmiar = null, bool kropki = false)
    {
        var rPr = new XElement(W + "rPr");
        if (gruby) rPr.Add(new XElement(W + "b"));
        if (skreslony) rPr.Add(new XElement(W + "strike"));
        if (kolor is not null) rPr.Add(new XElement(W + "color", A("val", kolor)));
        if (rozmiar is not null) rPr.Add(new XElement(W + "sz", A("val", rozmiar)), new XElement(W + "szCs", A("val", rozmiar)));
        if (kropki) rPr.Add(new XElement(W + "u", A("val", "dotted")));

        return new XElement(W + "r",
            rPr.HasElements ? rPr : null,
            new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), tekst));
    }

    private static XElement Tab() => new(W + "r", new XElement(W + "tab"));

    // Pole do wpisania: kropkowane podkreślenie. Puste — same twarde spacje (zwykłe spacje
    // na końcu wiersza Word zostawia bez podkreślenia); wypełnione — wartość z marginesem.
    private static XElement Pole(string? wartosc, int dlugoscPustego, int wyrownanie = 2) =>
        R(string.IsNullOrWhiteSpace(wartosc)
            ? new string(Nbsp, dlugoscPustego)
            : new string(Nbsp, wyrownanie) + wartosc + new string(Nbsp, wyrownanie), kropki: true);

    // Punkty 1–6: "1." z wiszącym wcięciem; nagłówek nie zostaje sam na dole strony.
    private static XElement Punkt(int numer, IEnumerable<XElement> naglowek, bool nowaStrona = false) =>
        P(Pp(lewe: Wciecie, wiszace: Wciecie, przed: 120, po: 120, razem: true, nowaStrona: nowaStrona),
            [R($"{numer}.", gruby: true), Tab(), .. naglowek]);

    private static XElement Podpunkt(char litera, IEnumerable<XElement> tresc) =>
        P(Pp(lewe: Wciecie + 170 + Wciecie, wiszace: Wciecie, po: 160), [R($"{litera})"), Tab(), .. tresc]);

    // "Niepotrzebne skreślić" — jak w wersji HTML: przy wybranym wariancie pozostałe są
    // przekreślone (zwykłe przekreślenie Worda, komisja może je zdjąć jednym kliknięciem).
    private static IEnumerable<XElement> Skresl(string[] warianty, string? wybrany, bool gruby = false)
    {
        for (var i = 0; i < warianty.Length; i++)
        {
            if (i > 0)
                yield return R(" / ", gruby);
            var skreslony = !string.IsNullOrEmpty(wybrany) && warianty[i] != wybrany;
            yield return R(warianty[i], gruby, skreslony);
        }
    }

    // ---------- Opakowanie w archiwum .docx ----------

    private const string TypyZawartosci = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Default Extension="xml" ContentType="application/xml"/>
          <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
          <Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/>
        </Types>
        """;

    private const string RelacjePakietu = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
        </Relationships>
        """;

    private const string RelacjeDokumentu = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
        </Relationships>
        """;

    // Jak papierowy wzór: Times New Roman 12 pt, interlinia 1,5, język polski (sprawdzanie pisowni).
    private const string Style = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
          <w:docDefaults>
            <w:rPrDefault><w:rPr>
              <w:rFonts w:ascii="Times New Roman" w:hAnsi="Times New Roman" w:eastAsia="Times New Roman" w:cs="Times New Roman"/>
              <w:sz w:val="24"/><w:szCs w:val="24"/>
              <w:lang w:val="pl-PL" w:eastAsia="pl-PL" w:bidi="ar-SA"/>
            </w:rPr></w:rPrDefault>
            <w:pPrDefault><w:pPr>
              <w:spacing w:after="160" w:line="360" w:lineRule="auto"/>
            </w:pPr></w:pPrDefault>
          </w:docDefaults>
          <w:style w:type="paragraph" w:default="1" w:styleId="Normal">
            <w:name w:val="Normal"/>
            <w:qFormat/>
          </w:style>
        </w:styles>
        """;

    private static byte[] Spakuj(XDocument dokument)
    {
        using var bufor = new MemoryStream();
        using (var zip = new ZipArchive(bufor, ZipArchiveMode.Create, leaveOpen: true))
        {
            // [Content_Types].xml jako pierwszy wpis — część czytników tego oczekuje.
            DodajTekst(zip, "[Content_Types].xml", TypyZawartosci);
            DodajTekst(zip, "_rels/.rels", RelacjePakietu);
            DodajTekst(zip, "word/_rels/document.xml.rels", RelacjeDokumentu);
            DodajTekst(zip, "word/styles.xml", Style);

            using var strumien = zip.CreateEntry("word/document.xml", CompressionLevel.Optimal).Open();
            using var xml = XmlWriter.Create(strumien, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
            dokument.Save(xml);
        }
        return bufor.ToArray();
    }

    private static void DodajTekst(ZipArchive zip, string nazwa, string tresc)
    {
        using var strumien = zip.CreateEntry(nazwa, CompressionLevel.Optimal).Open();
        var bajty = new UTF8Encoding(false).GetBytes(tresc);
        strumien.Write(bajty);
    }
}
