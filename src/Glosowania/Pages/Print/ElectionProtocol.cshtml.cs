using System.Globalization;
using Glosowania.Domain;
using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Print;

// Protokół wyborczy Komisji Skrutacyjnej wg Załącznika nr 1 do Ordynacji Wyborczej FANS.
// Zabezpieczone AuthorizePage("/Print/ElectionProtocol", "Admin") w Program.cs.
//
// Pola wpisywane przez komisję (numer, przedmiot, konkluzja) CELOWO nie są zapisywane
// w bazie — przychodzą jako parametry GET formularza i trafiają wyłącznie do wydruku.
// Wyjątek: miasto i skład komisji są stałe dla całego zjazdu, więc przy pierwszym wejściu
// podstawiamy je z "Ustawień zjazdu" (SettingsService); edycja tutaj ich nie zmienia.
// Liczby (uprawnieni, oddane, ważne, wyniki) pochodzą z ResultsService, który sam pilnuje,
// że są dostępne dopiero po zamknięciu głosowania (I6).
public class ElectionProtocolModel(ResultsService resultsService, SettingsService settingsService) : PageModel
{
    private static readonly CultureInfo Polski = CultureInfo.GetCultureInfo("pl-PL");

    public static readonly string[] Przedmioty = ["Wybór", "Odwołanie", "Inne"];
    public static readonly string[] RodzajeFunkcji = ["funkcję", "stanowisko", "Gospodarza Zjazdu"];
    public static readonly string[] Rozstrzygniecia = ["wybrany(a)", "odwołany(a)", "wskazany(a)"];

    public string VotingId { get; private set; } = "";
    public VotingResults? Wyniki { get; private set; }

    [BindProperty(SupportsGet = true)] public string? Numer { get; set; }
    [BindProperty(SupportsGet = true)] public string? Rok { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? Data { get; set; }
    [BindProperty(SupportsGet = true)] public string? Miasto { get; set; }
    [BindProperty(SupportsGet = true)] public string? Przedmiot { get; set; }
    [BindProperty(SupportsGet = true)] public string? OpisPrzedmiotu { get; set; }
    [BindProperty(SupportsGet = true)] public string? Przewodniczacy { get; set; }
    [BindProperty(SupportsGet = true)] public List<string?> Czlonkowie { get; set; } = [];
    [BindProperty(SupportsGet = true)] public int? WydaneKarty { get; set; }
    [BindProperty(SupportsGet = true)] public string? RodzajFunkcji { get; set; }
    [BindProperty(SupportsGet = true)] public string? NazwaFunkcji { get; set; }
    [BindProperty(SupportsGet = true)] public string? Rozstrzygniecie { get; set; }
    [BindProperty(SupportsGet = true)] public string? Osoba { get; set; }

    public const int LiczbaCzlonkow = SettingsService.LiczbaCzlonkow;

    public void OnGet(string votingId)
    {
        VotingId = votingId;
        Wyniki = resultsService.Policz(votingId);
        if (Wyniki is null)
            return;

        // Wartości domyślne przy pierwszym wejściu — komisja może je nadpisać w formularzu.
        Rok ??= DateTime.Now.Year.ToString(CultureInfo.InvariantCulture);
        Data ??= DateOnly.FromDateTime(DateTime.Now);
        OpisPrzedmiotu ??= Wyniki.Voting.Title;

        // Tylko przy pierwszym wejściu (bez parametrów formularza) — po "Utwórz protokół"
        // obowiązuje to, co komisja wpisała, nawet jeśli celowo wyczyściła pole.
        if (!Request.Query.Keys.Any(k => k != "handler"))
        {
            var ustawienia = settingsService.Wczytaj();
            Miasto = ustawienia.Miasto;
            Przewodniczacy = ustawienia.Przewodniczacy;
            Czlonkowie = ustawienia.Czlonkowie.ToList();
        }

        // Liczba unikalnych dostępów = tokeny wydane/aktywne w chwili otwarcia głosowania
        // (ten sam snapshot co "uprawnieni"). System nie wie, ile kartek fizycznie rozdano,
        // więc to tylko propozycja do poprawienia przez komisję.
        WydaneKarty ??= Wyniki.Voting.EligibleCount;

        while (Czlonkowie.Count < LiczbaCzlonkow)
            Czlonkowie.Add(null);
    }

    // Ten sam protokół jako .docx do dalszej edycji w Wordzie (ElectionProtocolDocx).
    // Dane jak w OnGet — przycisk "Pobierz .docx" wysyła ten sam formularz.
    public IActionResult OnGetDocx(string votingId)
    {
        OnGet(votingId);
        if (Wyniki is null)
            return RedirectToPage(new { votingId, handler = (string?)null });

        var numer = string.Concat($"{Numer}-{Rok}".Where(c => char.IsLetterOrDigit(c) || c == '-')).Trim('-');
        var nazwa = numer.Length == 0 ? "Protokół wyborczy.docx" : $"Protokół wyborczy {numer}.docx";
        return File(ElectionProtocolDocx.Utworz(this), ElectionProtocolDocx.ContentType, nazwa);
    }

    public string DataSlownie => Data?.ToString("d MMMM yyyy", Polski) ?? "";

    public static string Glosow(int liczba)
    {
        if (liczba == 1)
            return "głos";
        var jednosci = liczba % 10;
        var dziesiatki = liczba % 100;
        return jednosci is >= 2 and <= 4 && dziesiatki is < 12 or > 14 ? "głosy" : "głosów";
    }
}
