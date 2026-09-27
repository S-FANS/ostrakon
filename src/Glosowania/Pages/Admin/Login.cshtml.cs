using System.Security.Claims;
using Glosowania.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Admin;

public class LoginModel(AdminAuthService adminAuth, LoginRateLimiter rateLimiter) : PageModel
{
    // Jeden wspólny operator, więc jeden stały klucz partycji w limiterze (dzielonym
    // z logowaniem tokenem) zamiast per-token_id.
    private const string RateLimitKey = "admin-panel";

    [BindProperty]
    public string? Haslo { get; set; }

    [BindProperty]
    public string? HasloPotwierdzenie { get; set; }

    public bool TrzebaUstawicHaslo => !adminAuth.HasloJestUstawione;
    public string? Blad { get; private set; }

    public void OnGet()
    {
    }

    public IActionResult OnPostUstaw()
    {
        if (adminAuth.HasloJestUstawione)
        {
            // Hasło już ustawione przez kogoś innego w międzyczasie — nie nadpisujemy go domyślną ścieżką.
            Blad = "Hasło administratora jest już ustawione. Zaloguj się.";
            return Page();
        }

        if (string.IsNullOrEmpty(Haslo) || Haslo.Length < 8)
        {
            Blad = "Hasło musi mieć co najmniej 8 znaków.";
            return Page();
        }

        if (Haslo != HasloPotwierdzenie)
        {
            Blad = "Hasła nie są takie same.";
            return Page();
        }

        adminAuth.UstawHaslo(Haslo);
        return RedirectToPage("Login");
    }

    public async Task<IActionResult> OnPostZalogujAsync()
    {
        if (!rateLimiter.PozwolNaProbe(RateLimitKey))
        {
            Blad = "Zbyt wiele prób. Spróbuj ponownie za kilka minut.";
            return Page();
        }

        if (Haslo is null || !adminAuth.WeryfikujHaslo(Haslo))
        {
            rateLimiter.ZgloszNieudanaProbe(RateLimitKey);
            Blad = "Nieprawidłowe hasło.";
            return Page();
        }

        rateLimiter.ZgloszUdanaProbe(RateLimitKey);

        var tozsamosc = new ClaimsIdentity(AdminAuthService.SchemeName);
        tozsamosc.AddClaim(new Claim(ClaimTypes.Role, "admin"));
        await HttpContext.SignInAsync(AdminAuthService.SchemeName, new ClaimsPrincipal(tozsamosc));

        return RedirectToPage("Votings");
    }

    public async Task<IActionResult> OnPostWylogujAsync()
    {
        await HttpContext.SignOutAsync(AdminAuthService.SchemeName);
        return RedirectToPage("Login");
    }
}
