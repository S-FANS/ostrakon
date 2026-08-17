using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Admin;

// Zabezpieczone konwencją AuthorizeFolder("/Admin", "Admin") w Program.cs.
public class TokensModel(TokenService tokenService) : PageModel
{
    [BindProperty]
    public string? RawToken { get; set; }

    public string? Komunikat { get; private set; }
    public bool Sukces { get; private set; }

    public void OnGet()
    {
    }

    public IActionResult OnPost()
    {
        if (string.IsNullOrWhiteSpace(RawToken))
        {
            Komunikat = "Podaj token z zapasowej kartki.";
            return Page();
        }

        var wynik = tokenService.ActivateReserve(RawToken);
        (Sukces, Komunikat) = wynik switch
        {
            TokenService.ActivateReserveResult.Aktywowano => (true, "Token aktywowany — karta jest teraz gotowa do użycia."),
            TokenService.ActivateReserveResult.NieJestRezerwowy => (false, "Ten token nie jest tokenem rezerwowym (albo już był aktywowany)."),
            _ => (false, "Nie znaleziono takiego tokenu.")
        };
        RawToken = null;
        return Page();
    }
}
