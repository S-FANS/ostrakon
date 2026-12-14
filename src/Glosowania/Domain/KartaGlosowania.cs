namespace Glosowania.Domain;

public enum OcenaKarty
{
    Wazna,
    Niewazna,   // pusta karta — przyjmowana i liczona jako głos NIEWAŻNY
    Odrzucona   // karta sprzeczna (np. dwa zaznaczenia przy jednej osobie) — nie trafia do urny
}

// Reguły karty do głosowania — czysta logika, bez I/O. Jedno miejsce, które wie,
// jak opcje układają się w "pytania" (grupy) i jaka karta jest dopuszczalna; używają
// jej BallotService (walidacja przed zapisem), ResultsService (grupy do liczenia)
// i Vote/Index (grupowanie kandydatów na ekranie).
public static class KartaGlosowania
{
    // Lista osób: każda osoba to TRZY kolejne opcje (Za/Przeciw/Wstrzymuję się — patrz
    // PersonListOptions), w tej kolejności wygenerowane przez VotingService. Pozostałe typy
    // to jedno pytanie. Indeks = pozycja opcji po ORDER BY sort_order.
    public static int Grupa(VotingType typ, int indeksOpcji) =>
        typ.MaKarteOsob() ? indeksOpcji / PersonListOptions.Captions.Length : 0;

    // Pusta karta (brak jakiegokolwiek zaznaczenia) jest zawsze przyjmowana i liczona jako
    // głos nieważny — odpowiednik niewypełnionej karty papierowej wrzuconej do urny.
    // Karta częściowo wypełniona albo sprzeczna jest odrzucana: ekran głosowania nie
    // pozwala jej wysłać, więc do serwera trafia tylko przy ręcznie spreparowanym żądaniu.
    public static OcenaKarty Ocen(
        VotingType typ, int maxSelections, IReadOnlyList<Option> opcjeWKolejnosci, IReadOnlyCollection<string> wybrane)
    {
        var indeksy = opcjeWKolejnosci.Select((o, i) => (o.Id, i)).ToDictionary(x => x.Id, x => x.i);

        // Opcje z formularza NIGDY nie są ufane samodzielnie — muszą realnie należeć do
        // tego głosowania, inaczej ktoś mógłby wstrzyknąć option_id z innego voting_id.
        if (wybrane.Any(id => !indeksy.ContainsKey(id)))
            return OcenaKarty.Odrzucona;

        if (wybrane.Count == 0)
            return OcenaKarty.Niewazna;

        var zaznaczeniaPerGrupa = wybrane
            .GroupBy(id => Grupa(typ, indeksy[id]))
            .ToDictionary(g => g.Key, g => g.Select(id => opcjeWKolejnosci[indeksy[id]]).ToList());

        if (typ.MaKarteOsob())
        {
            // Dokładnie jedno zaznaczenie przy każdej osobie: bez tego "pominięcie" osoby
            // byłoby trzecim, ukrytym sposobem na wstrzymanie się, obok jawnej opcji
            // "Wstrzymuję się" — dwa różne zapisy tego samego utrudniałyby audyt i protokół.
            var liczbaOsob = opcjeWKolejnosci.Count / PersonListOptions.Captions.Length;
            var kompletna = zaznaczeniaPerGrupa.Count == liczbaOsob && zaznaczeniaPerGrupa.Values.All(z => z.Count == 1);
            if (!kompletna)
                return OcenaKarty.Odrzucona;

            // Wybory do organu: "Za" najwyżej przy maxSelections osobach (= liczba mandatów). Przy zwykłej
            // liście osób max_selections jest tylko informacyjne (starsze głosowania mogą
            // mieć tam cokolwiek), więc limit sprawdzamy wyłącznie dla tego typu.
            if (typ == VotingType.SeatElection
                && wybrane.Count(id => opcjeWKolejnosci[indeksy[id]].Kind == OptionKind.For) > maxSelections)
                return OcenaKarty.Odrzucona;

            return OcenaKarty.Wazna;
        }

        if (wybrane.Count > maxSelections)
            return OcenaKarty.Odrzucona;

        // "Wstrzymuję się" razem z inną opcją to karta sprzeczna.
        if (wybrane.Count > 1 && zaznaczeniaPerGrupa.Values.SelectMany(z => z).Any(o => o.Kind == OptionKind.Abstain))
            return OcenaKarty.Odrzucona;

        return OcenaKarty.Wazna;
    }
}
