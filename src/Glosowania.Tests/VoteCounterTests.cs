using Glosowania.Domain;
using Xunit;

namespace Glosowania.Tests;

// VoteCounter jest jedynym miejscem w projekcie, gdzie błąd jest cichy i katastrofalny
// (CLAUDE.md sekcja 7). Pokrywają pełną macierz: progi x podstawy x wstrzymujący się
// x karty nieważne x przypadki brzegowe. Definicje progów — Ordynacja Wyborcza FANS
// (cytaty w Domain/Threshold.cs). VoteCounter nie przyjmuje VotingType — rozróżnia tylko
// rolę opcji (OptionKind) i pytanie (Group), więc "typy" sprawdzamy przez układ opcji.
public sealed class VoteCounterTests
{
    private static OptionVotes Za(int glosy, int grupa = 0) => new($"za{grupa}", glosy, OptionKind.For, grupa);
    private static OptionVotes Przeciw(int glosy, int grupa = 0) => new($"przeciw{grupa}", glosy, OptionKind.Against, grupa);
    private static OptionVotes Wstrzym(int glosy, int grupa = 0) => new($"wstrzym{grupa}", glosy, OptionKind.Abstain, grupa);
    private static OptionVotes Wybor(string id, int glosy) => new(id, glosy);

    // Uchwała: ważne = za + przeciw + wstrzymujący; oddane = ważne + nieważne (puste).
    private static VoteCounterResult Uchwala(
        int za, int przeciw, int wstrzym, Threshold prog,
        ThresholdBase podstawa = ThresholdBase.ValidVotes, int niewazne = 0, int uprawnieni = 0, double? procent = null)
    {
        var wazne = za + przeciw + wstrzym;
        return VoteCounter.Policz(new VoteCounterInput(
            prog, procent, podstawa, uprawnieni, wazne + niewazne, wazne,
            [Za(za), Przeciw(przeciw), Wstrzym(wstrzym)]));
    }

    private static OptionResult Opcja(VoteCounterResult wynik, string id) => wynik.Options.Single(o => o.OptionId == id);

    // ===== Zwykła większość: za > przeciw, wstrzymujący się nie liczą się =====

    [Fact]
    public void Zwykla_PrzykladZeStatutu_ZaWiecejNizPrzeciwPrzechodziMimoWieluWstrzymujacych()
    {
        var wynik = Uchwala(za: 10, przeciw: 8, wstrzym: 5, Threshold.Simple);

        Assert.True(Opcja(wynik, "za0").Passed);
        Assert.Equal(18, Opcja(wynik, "za0").Base); // 23 ważne − 5 wstrzymujących
    }

    [Fact]
    public void Zwykla_RemisZaPrzeciwNiePrzechodzi()
    {
        Assert.False(Opcja(Uchwala(za: 9, przeciw: 9, wstrzym: 20, Threshold.Simple), "za0").Passed);
    }

    [Fact]
    public void Zwykla_JedenGlosPrzewagiPrzechodzi()
    {
        Assert.True(Opcja(Uchwala(za: 10, przeciw: 9, wstrzym: 0, Threshold.Simple), "za0").Passed);
    }

    [Fact]
    public void Zwykla_WszyscyWstrzymaliSie_PodstawaZeroNicNiePrzechodzi()
    {
        var wynik = Uchwala(za: 0, przeciw: 0, wstrzym: 12, Threshold.Simple);

        Assert.Equal(0, Opcja(wynik, "za0").Base);
        Assert.False(Opcja(wynik, "za0").Passed);
    }

    [Fact]
    public void Zwykla_KartyNiewazneNieLiczaSie()
    {
        var wynik = Uchwala(za: 3, przeciw: 2, wstrzym: 0, Threshold.Simple, niewazne: 20);

        Assert.Equal(5, Opcja(wynik, "za0").Base);
        Assert.True(Opcja(wynik, "za0").Passed);
    }

    // ===== Bezwzględna większość: za > przeciw + wstrzymujący =====

    [Fact]
    public void Bezwzgledna_PrzykladZeStatutu_WstrzymujacySieDzialajaJakPrzeciw()
    {
        var wynik = Uchwala(za: 10, przeciw: 8, wstrzym: 5, Threshold.Absolute);

        Assert.False(Opcja(wynik, "za0").Passed); // 10 > 13? nie
        Assert.Equal(23, Opcja(wynik, "za0").Base);
    }

    [Fact]
    public void Bezwzgledna_ZaRownePrzeciwPlusWstrzymujacyNiePrzechodzi()
    {
        Assert.False(Opcja(Uchwala(za: 13, przeciw: 8, wstrzym: 5, Threshold.Absolute), "za0").Passed);
    }

    [Fact]
    public void Bezwzgledna_ZaWiecejNizPrzeciwPlusWstrzymujacyPrzechodzi()
    {
        Assert.True(Opcja(Uchwala(za: 14, przeciw: 8, wstrzym: 5, Threshold.Absolute), "za0").Passed);
    }

    // ===== Większość kwalifikowana =====

    [Fact]
    public void DwieTrzecie_DokladnieDwieTrzecieNiePrzechodzi()
    {
        // Ścisła nierówność — ustalenie z operatorem (VoteCounter.Przeszlo).
        Assert.False(Opcja(Uchwala(za: 20, przeciw: 10, wstrzym: 0, Threshold.TwoThirds), "za0").Passed);
    }

    [Fact]
    public void DwieTrzecie_PowyzejPrzechodzi()
    {
        Assert.True(Opcja(Uchwala(za: 21, przeciw: 9, wstrzym: 0, Threshold.TwoThirds), "za0").Passed);
    }

    [Fact]
    public void DwieTrzecie_WstrzymujacySieSaWPodstawie()
    {
        // 20 za z 30 ważnych (5 przeciw, 5 wstrzym) = dokładnie 2/3 -> nie przechodzi.
        // Gdyby wstrzymujący byli wyłączeni (jak przy zwykłej), 20 z 25 by przeszło.
        Assert.False(Opcja(Uchwala(za: 20, przeciw: 5, wstrzym: 5, Threshold.TwoThirds), "za0").Passed);
    }

    [Fact]
    public void Wlasny_UzywaThresholdPercent()
    {
        Assert.False(Opcja(Uchwala(za: 75, przeciw: 25, wstrzym: 0, Threshold.Custom, procent: 75), "za0").Passed);
        Assert.True(Opcja(Uchwala(za: 76, przeciw: 24, wstrzym: 0, Threshold.Custom, procent: 75), "za0").Passed);
    }

    [Fact]
    public void Wlasny_BezThresholdPercentRzucaWyjatek()
    {
        Assert.Throws<ArgumentException>(() => Uchwala(za: 1, przeciw: 0, wstrzym: 0, Threshold.Custom));
    }

    // ===== Podstawy (dla bezwzględnej/kwalifikowanej) =====

    [Fact]
    public void Podstawa_GlosyWazne_BezKartNiewaznych()
    {
        var wynik = Uchwala(za: 10, przeciw: 5, wstrzym: 0, Threshold.Absolute, niewazne: 20);

        Assert.Equal(15, Opcja(wynik, "za0").Base);
        Assert.True(Opcja(wynik, "za0").Passed);
    }

    [Fact]
    public void Podstawa_WszystkieOddane_ZKartamiNiewaznymi()
    {
        var wynik = Uchwala(za: 10, przeciw: 5, wstrzym: 0, Threshold.Absolute, ThresholdBase.AllCast, niewazne: 20);

        Assert.Equal(35, Opcja(wynik, "za0").Base);
        Assert.False(Opcja(wynik, "za0").Passed);
    }

    [Theory]
    [InlineData(16, true)]
    [InlineData(15, false)]
    public void Podstawa_Uprawnieni_PonadPolowaSkladu(int za, bool przeszla)
    {
        var wynik = Uchwala(za, przeciw: 0, wstrzym: 0, Threshold.Absolute, ThresholdBase.Eligible, uprawnieni: 30);

        Assert.Equal(30, Opcja(wynik, "za0").Base);
        Assert.Equal(przeszla, Opcja(wynik, "za0").Passed);
    }

    [Fact]
    public void Zwykla_IgnorujePodstaweInnaNizGlosyWazne()
    {
        // VotingService nie pozwala połączyć zwykłej z inną podstawą; gdyby jednak — silnik
        // i tak liczy wg definicji statutu (za > przeciw).
        var wynik = Uchwala(za: 10, przeciw: 8, wstrzym: 5, Threshold.Simple, ThresholdBase.Eligible, uprawnieni: 100);

        Assert.Equal(18, Opcja(wynik, "za0").Base);
        Assert.True(Opcja(wynik, "za0").Passed);
    }

    // ===== Przeciw / Wstrzymuję się nie są oceniane =====

    [Fact]
    public void PrzeciwIWstrzymujeSieNieSaOceniane()
    {
        var wynik = Uchwala(za: 1, przeciw: 20, wstrzym: 3, Threshold.Simple);

        Assert.False(Opcja(wynik, "przeciw0").Evaluated);
        Assert.False(Opcja(wynik, "przeciw0").Passed);
        Assert.False(Opcja(wynik, "wstrzym0").Evaluated);
        Assert.True(Opcja(wynik, "za0").Evaluated);
    }

    // ===== Przypadki brzegowe =====

    [Fact]
    public void ZeroGlosow_NicNiePrzechodzi()
    {
        var wynik = Uchwala(za: 0, przeciw: 0, wstrzym: 0, Threshold.Simple);

        Assert.All(wynik.Options, o => Assert.False(o.Passed));
        Assert.Equal(0, Opcja(wynik, "za0").Base);
    }

    [Fact]
    public void SameKartyNiewazne_NicNiePrzechodzi()
    {
        var wynik = Uchwala(za: 0, przeciw: 0, wstrzym: 0, Threshold.Absolute, ThresholdBase.AllCast, niewazne: 10);

        Assert.Equal(10, Opcja(wynik, "za0").Base);
        Assert.All(wynik.Options, o => Assert.False(o.Passed));
    }

    // ===== Lista osób: każda osoba to osobne pytanie z własną podstawą =====

    [Fact]
    public void ListaOsob_WstrzymujacyOdejmowaniTylkoWGrupieTejOsoby()
    {
        // 10 ważnych kart. Osoba 0: 4 za, 3 przeciw, 3 wstrzym. Osoba 1: 4 za, 6 przeciw.
        var wynik = VoteCounter.Policz(new VoteCounterInput(
            Threshold.Simple, null, ThresholdBase.ValidVotes, 0, 10, 10,
            [Za(4, 0), Przeciw(3, 0), Wstrzym(3, 0), Za(4, 1), Przeciw(6, 1), Wstrzym(0, 1)]));

        Assert.Equal(7, Opcja(wynik, "za0").Base);
        Assert.True(Opcja(wynik, "za0").Passed);   // 4 > 3
        Assert.Equal(10, Opcja(wynik, "za1").Base);
        Assert.False(Opcja(wynik, "za1").Passed);  // 4 > 6? nie
    }

    // ===== Wybór spośród opcji (kandydaci, warianty) =====

    [Fact]
    public void WyborWielokrotny_KazdaOpcjaOcenianaNiezaleznie()
    {
        var wynik = VoteCounter.Policz(new VoteCounterInput(
            Threshold.Absolute, null, ThresholdBase.ValidVotes, 0, 20, 20,
            [Wybor("a", 15), Wybor("b", 5), Wybor("c", 11)]));

        Assert.True(Opcja(wynik, "a").Passed);
        Assert.False(Opcja(wynik, "b").Passed);
        Assert.True(Opcja(wynik, "c").Passed);
    }

    [Fact]
    public void WyborZOpcjaWstrzymujeSie_ZwyklaWylaczaWstrzymujacych()
    {
        // 20 ważnych kart: A 9, B 5, wstrzymało się 6. Zwykła: 9 > 1/2 · 14 = 7 -> przechodzi.
        // Bezwzględna: 9 > 10? nie.
        OptionVotes[] glosy = [Wybor("a", 9), Wybor("b", 5), new("w", 6, OptionKind.Abstain)];

        var zwykla = VoteCounter.Policz(new VoteCounterInput(Threshold.Simple, null, ThresholdBase.ValidVotes, 0, 20, 20, glosy));
        var bezwzgledna = VoteCounter.Policz(new VoteCounterInput(Threshold.Absolute, null, ThresholdBase.ValidVotes, 0, 20, 20, glosy));

        Assert.True(Opcja(zwykla, "a").Passed);
        Assert.False(Opcja(bezwzgledna, "a").Passed);
    }

    // ===== Ranking mandatów (wybory do Prezydium, Ordynacja FANS) =====
    // "1. Członkowie Prezydium FANS są wybierani zwykłą większością głosów" — to FILTR:
    // do rankingu wchodzą tylko kandydaci ze zwykłą większością (za > przeciw).
    // "2. Czterech kandydatów z najwyższymi wynikami w głosowaniu uzyskuje mandaty" —
    // wynik to liczba głosów "za". Remis rozstrzyga dodatkowe głosowanie tylko wtedy,
    // gdy uniemożliwia wyłonienie pełnego składu.

    // Kandydat k = grupa k: za / przeciw / wstrzymuję się.
    private static VoteCounterResult Prezydium(int mandaty, params (int Za, int Przeciw, int Wstrzym)[] kandydaci)
    {
        var glosy = kandydaci.SelectMany((k, g) => new[] { Za(k.Za, g), Przeciw(k.Przeciw, g), Wstrzym(k.Wstrzym, g) }).ToList();
        var wazne = kandydaci.Length == 0 ? 0 : kandydaci[0].Za + kandydaci[0].Przeciw + kandydaci[0].Wstrzym;
        return VoteCounter.Policz(new VoteCounterInput(
            Threshold.Simple, null, ThresholdBase.ValidVotes, 30, wazne, wazne, glosy, Seats: mandaty));
    }

    private static string[] Wybrani(VoteCounterResult wynik) =>
        wynik.Options.Where(o => o.Passed).Select(o => o.OptionId).Order().ToArray();

    private static string[] WRemisie(VoteCounterResult wynik) =>
        wynik.Options.Where(o => o.Tie).Select(o => o.OptionId).Order().ToArray();

    [Fact]
    public void Ranking_CzterechZNajwiekszaLiczbaZaDostajeMandaty()
    {
        var wynik = Prezydium(4, (20, 5, 5), (18, 10, 2), (3, 25, 2), (15, 10, 5), (12, 3, 15), (11, 1, 18));

        Assert.Equal(["za0", "za1", "za3", "za4"], Wybrani(wynik));
        Assert.Empty(WRemisie(wynik));
        Assert.Equal(4, wynik.Seats);
    }

    [Fact]
    public void Ranking_BezZwyklejWiekszosciNieWchodziDoRankingu()
    {
        // Kandydat 0 ma najwięcej "za" (20), ale 25 przeciw — bez mandatu.
        // Mandat dostaje kandydat 1 z 5 za, bo ma zwykłą większość (5 > 1).
        var wynik = Prezydium(1, (20, 25, 0), (5, 1, 39));

        Assert.Equal(["za1"], Wybrani(wynik));
        Assert.False(Opcja(wynik, "za0").Qualified);
        Assert.True(Opcja(wynik, "za1").Qualified);
    }

    [Fact]
    public void Ranking_RemisZaPrzeciwToBrakWiekszosci()
    {
        var wynik = Prezydium(4, (10, 10, 10), (12, 3, 15));

        Assert.Equal(["za1"], Wybrani(wynik));
    }

    [Fact]
    public void Ranking_MniejKandydatowZWiekszosciaNizMandatow_ResztaNieobsadzona()
    {
        var wynik = Prezydium(4, (20, 5, 5), (18, 10, 2), (15, 10, 5), (8, 20, 2), (5, 5, 20));

        Assert.Equal(["za0", "za1", "za2"], Wybrani(wynik));
        Assert.Empty(WRemisie(wynik));
    }

    [Fact]
    public void Ranking_LiczySieTylkoZa_NieRoznicaZaPrzeciw()
    {
        // 1 mandat, obaj z większością. A: 15 za / 14 przeciw. B: 14 za / 0 przeciw. Wygrywa A.
        var wynik = Prezydium(1, (15, 14, 1), (14, 0, 16));

        Assert.Equal(["za0"], Wybrani(wynik));
    }

    [Fact]
    public void Ranking_RemisNaGranicyMandatow_NikogoZRemisuNieWybieraIOznaczaRemis()
    {
        // Miejsca 4 i 5 mają po 10 za (obaj z większością) — jeden wolny mandat dla dwóch osób.
        var wynik = Prezydium(4, (20, 5, 5), (18, 10, 2), (15, 10, 5), (10, 5, 15), (10, 9, 11), (2, 20, 8));

        Assert.Equal(["za0", "za1", "za2"], Wybrani(wynik));
        Assert.Equal(["za3", "za4"], WRemisie(wynik));
    }

    [Fact]
    public void Ranking_RownyWynikKandydataBezWiekszosciNieTworzyRemisu()
    {
        // Kandydat 3 i 4 po 10 za, ale 4 nie ma większości (10 < 15) — mandat dla 3, bez remisu.
        var wynik = Prezydium(4, (20, 5, 5), (18, 10, 2), (15, 10, 5), (10, 5, 15), (10, 15, 5));

        Assert.Equal(["za0", "za1", "za2", "za3"], Wybrani(wynik));
        Assert.Empty(WRemisie(wynik));
    }

    [Fact]
    public void Ranking_RemisWewnatrzPuliMandatow_NieJestRemisem()
    {
        var wynik = Prezydium(4, (20, 5, 5), (20, 5, 5), (15, 10, 5), (12, 10, 8), (2, 20, 8));

        Assert.Equal(["za0", "za1", "za2", "za3"], Wybrani(wynik));
        Assert.Empty(WRemisie(wynik));
    }

    [Fact]
    public void Ranking_RemisDokladnieWypelniajacyMandaty_WszyscyWybrani()
    {
        var wynik = Prezydium(4, (20, 5, 5), (18, 5, 7), (12, 10, 8), (12, 3, 15), (11, 1, 18));

        Assert.Equal(["za0", "za1", "za2", "za3"], Wybrani(wynik));
        Assert.Empty(WRemisie(wynik));
    }

    [Fact]
    public void Ranking_RemisTrzechOJedenMandat()
    {
        var wynik = Prezydium(4, (20, 5, 5), (18, 5, 7), (15, 10, 5), (9, 8, 13), (9, 1, 20), (9, 2, 19));

        Assert.Equal(["za0", "za1", "za2"], Wybrani(wynik));
        Assert.Equal(["za3", "za4", "za5"], WRemisie(wynik));
    }

    [Fact]
    public void Ranking_ZeroGlosow_NiktNieMaWiekszosci()
    {
        var wynik = Prezydium(4, (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0));

        Assert.Empty(Wybrani(wynik));
        Assert.Empty(WRemisie(wynik));
    }

    [Fact]
    public void Ranking_PrzeciwIWstrzymujeSieNigdyNieSaWybrane()
    {
        var wynik = Prezydium(4, (25, 1, 4), (25, 2, 3), (25, 3, 2), (25, 4, 1), (25, 5, 0));

        Assert.All(wynik.Options.Where(o => !o.OptionId.StartsWith("za")), o =>
        {
            Assert.False(o.Passed);
            Assert.False(o.Tie);
            Assert.False(o.Evaluated);
        });
    }

    [Fact]
    public void BezMandatow_ZadnaOpcjaNieJestWRemisie_AStareRegulyBezZmian()
    {
        var wynik = Uchwala(za: 9, przeciw: 9, wstrzym: 0, Threshold.Simple);

        Assert.Null(wynik.Seats);
        Assert.False(Opcja(wynik, "za0").Tie);
        Assert.False(Opcja(wynik, "za0").Passed);
    }
}
