using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Admin;

// Zabezpieczone konwencją AuthorizeFolder("/Admin", "Admin") w Program.cs.
//
// Anulowanie tokenów jest celowo "niewygodne": trzeba przepisać słowo potwierdzenia
// (a przy anulowaniu wszystkich — także liczbę anulowanych kartek). Jedno przypadkowe
// kliknięcie w trakcie zjazdu nie może odebrać ludziom prawa głosu.
public class TokensModel(TokenService tokenService) : PageModel
{
    public const string SlowoAnuluj = "ANULUJ";
    public const string SlowoAnulujWszystkie = "ANULUJ WSZYSTKIE";

    [BindProperty]
    public string? RawToken { get; set; }

    [BindProperty]
    public string? Potwierdzenie { get; set; }

    [BindProperty]
    public int? PotwierdzonaLiczba { get; set; }

    public string? Komunikat { get; private set; }
    public bool Sukces { get; private set; }
    public Dictionary<string, int> Pula { get; private set; } = [];

    // Anulowanie wszystkich obejmuje każdy token, który nie jest jeszcze anulowany.
    public int DoAnulowania => Pula.Where(p => p.Key != "revoked").Sum(p => p.Value);

    public void OnGet() => Pula = tokenService.CountByStatus();

    public IActionResult OnPostAktywuj()
    {
        if (string.IsNullOrWhiteSpace(RawToken))
            return Wynik(false, "Podaj token z zapasowej kartki.");

        return tokenService.ActivateReserve(RawToken) switch
        {
            TokenService.ActivateReserveResult.Aktywowano => Wynik(true, "Token aktywowany — karta jest teraz gotowa do użycia."),
            TokenService.ActivateReserveResult.NieJestRezerwowy => Wynik(false, "Ten token nie jest tokenem rezerwowym (albo już był aktywowany)."),
            _ => Wynik(false, "Nie znaleziono takiego tokenu.")
        };
    }

    public IActionResult OnPostAnuluj()
    {
        if (string.IsNullOrWhiteSpace(RawToken))
            return Wynik(false, "Podaj token z kartki, którą chcesz anulować.");
        if (Potwierdzenie?.Trim() != SlowoAnuluj)
            return Wynik(false, $"Token NIE został anulowany — w polu potwierdzenia wpisz dokładnie: {SlowoAnuluj}");

        return tokenService.Revoke(RawToken) switch
        {
            TokenService.RevokeResult.Anulowano => Wynik(true, "Token anulowany — tą kartką nie da się już zalogować ani zagłosować."),
            TokenService.RevokeResult.JuzAnulowany => Wynik(false, "Ten token był już anulowany."),
            _ => Wynik(false, "Nie znaleziono takiego tokenu.")
        };
    }

    public IActionResult OnPostAnulujWszystkie()
    {
        Pula = tokenService.CountByStatus();

        if (Potwierdzenie?.Trim() != SlowoAnulujWszystkie || PotwierdzonaLiczba != DoAnulowania)
            return Wynik(false,
                $"Tokeny NIE zostały anulowane — wpisz dokładnie „{SlowoAnulujWszystkie}” oraz liczbę tokenów do anulowania ({DoAnulowania}).");

        var (wynik, liczba) = tokenService.RevokeAll();
        return wynik == TokenService.RevokeAllResult.TrwaGlosowanie
            ? Wynik(false, "Nie można anulować wszystkich tokenów, gdy trwa głosowanie. Najpierw je zamknij.")
            : Wynik(true, $"Anulowano {liczba} tokenów. Wygeneruj i wydrukuj nową pulę.");
    }

    private PageResult Wynik(bool sukces, string komunikat)
    {
        Sukces = sukces;
        Komunikat = komunikat;
        RawToken = null;
        Potwierdzenie = null;
        PotwierdzonaLiczba = null;
        Pula = tokenService.CountByStatus();
        return Page();
    }
}
