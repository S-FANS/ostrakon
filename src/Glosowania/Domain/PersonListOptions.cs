namespace Glosowania.Domain;

// Wspólne stałe dla typu VotingType.PersonList i uchwały — jedno miejsce, które zna
// podpisy "Za / Przeciw / Wstrzymuję się" i format etykiety "Kandydat — Za" używany
// zarówno przy tworzeniu opcji (VotingService), jak i przy grupowaniu ich z powrotem
// na ekranie głosowania (Vote/Index). Etykieta jest w pełni samoopisująca celowo:
// dzięki temu Admin/Results, Projector/Results i Print/ElectionProtocol pokazują wyniki
// tego typu bez ŻADNEJ specjalnej logiki. Rolę opcji w liczeniu niesie option.kind
// (Kinds), NIE etykieta.
public static class PersonListOptions
{
    public static readonly string[] Captions = ["Za", "Przeciw", "Wstrzymuję się"];
    public static readonly OptionKind[] Kinds = [OptionKind.For, OptionKind.Against, OptionKind.Abstain];

    public static string BudujEtykiete(string kandydat, int indeksWyboru) =>
        $"{kandydat} — {Captions[indeksWyboru]}";

    // Odwrotność BudujEtykiete(kandydat, 0) — bezpieczna, bo etykieta z indeksem 0
    // zawsze kończy się dokładnie tym sufiksem (sama go generujemy).
    public static string NazwaKandydata(string etykietaZa)
    {
        var sufiks = $" — {Captions[0]}";
        return etykietaZa.EndsWith(sufiks, StringComparison.Ordinal)
            ? etykietaZa[..^sufiks.Length]
            : etykietaZa;
    }
}
