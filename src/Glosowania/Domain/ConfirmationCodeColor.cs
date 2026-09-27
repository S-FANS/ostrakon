namespace Glosowania.Domain;

// Kolor kodu potwierdzenia — wyłącznie pomoc w wyszukiwaniu: głosujący zapamiętuje
// "mój kod jest czerwony", a na liście kodów najpierw szuka grupy czerwonej, potem
// swojego kodu w niej (zamiast przeglądać 30 ciągów po kolei).
//
// Kolor jest CZYSTĄ FUNKCJĄ samego kodu — nigdzie nie jest zapisywany. Nie dodawaj
// kolumny "color" do confirmation_code: kolor nie niesie żadnej informacji ponad
// kod, który i tak jest publikowany po zamknięciu. Kod jest losowy (CSPRNG), więc
// kolor też jest losowy i niezależny od treści głosu oraz od kolejności głosowania.
//
// Nazwy klas CSS mają tę samą długość ("kod-k0".."kod-k4") — nie zamieniaj na
// "kod-czerwony" itp. Strona z kodem nie jest objęta I8 (kod nie zależy od wyboru),
// ale nie ma powodu dokładać zmiennej długości tam, gdzie da się jej uniknąć.
//
// Tylko 5 barw, wszystkie z kontrastem >= 5,8:1 na białym tle i o wyraźnie
// różnych nazwach — przy starszej publiczności odcienie "turkusowy vs niebieski"
// byłyby mylące. Nazwa koloru zawsze jest wypisana obok (daltonizm, sekcja 9:
// żadnej informacji przekazywanej samym kolorem).
public static class ConfirmationCodeColor
{
    public sealed record Kolor(int Indeks, string Nazwa)
    {
        public string KlasaCss => $"kod-k{Indeks}";
    }

    public static readonly IReadOnlyList<Kolor> Paleta =
    [
        new(0, "czerwony"),
        new(1, "niebieski"),
        new(2, "zielony"),
        new(3, "fioletowy"),
        new(4, "pomarańczowy"),
    ];

    public static Kolor Dla(string kod)
    {
        // Suma kodów znaków modulo liczba barw — prosta, deterministyczna,
        // sprawdzalna ręcznie przez audytora. Przy losowym kodzie rozkład jest
        // w przybliżeniu równomierny.
        var suma = 0;
        foreach (var znak in kod)
        {
            suma += znak;
        }
        return Paleta[suma % Paleta.Count];
    }
}
