using System.Security.Claims;
using Glosowania.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages;

public enum KrokLogowania
{
    WprowadzToken,
    UstawPin,
    PodajPin
}

// Logowanie tokenem + ustawianie PIN-u przy pierwszym użyciu (CLAUDE.md Etap 2).
// Token z ukrytego pola jest weryfikowany OD NOWA na każdym kroku — token_id
// przesłany przez klienta nigdy nie jest ufany samodzielnie, żeby nikt nie mógł
// podstawić cudzego token_id i np. ustawić mu PIN bez znajomości surowego tokenu.
public class IndexModel(TokenService tokenService, LoginRateLimiter rateLimiter) : PageModel
{
    public KrokLogowania Krok { get; private set; } = KrokLogowania.WprowadzToken;

    [BindProperty]
    public string? Token { get; set; }

    [BindProperty]
    public string? Pin { get; set; }

    [BindProperty]
    public string? PinPotwierdzenie { get; set; }

    public string? Blad { get; private set; }

    public void OnGet()
    {
        // Np. "token anulowany" po wylogowaniu przez Vote/Index.
        Blad = TempData["Blad"] as string;
    }

    public IActionResult OnPostSzukaj()
    {
        if (string.IsNullOrWhiteSpace(Token))
        {
            Blad = "Podaj token.";
            return Page();
        }

        var wiersz = tokenService.FindByRawToken(Token);
        if (wiersz is null || !wiersz.MozeSieLogowac)
        {
            Blad = "Nieprawidłowy token.";
            Token = null;
            return Page();
        }

        Krok = wiersz.PinHash is null ? KrokLogowania.UstawPin : KrokLogowania.PodajPin;
        return Page();
    }

    public async Task<IActionResult> OnPostUstawPinAsync()
    {
        var wiersz = ZnajdzToken();
        if (wiersz is null)
            return Page();

        if (wiersz.PinHash is not null)
        {
            // Ktoś wrócił na ten krok mimo że PIN już ustawiono (np. cofnięcie w przeglądarce) —
            // każemy się zalogować normalnie zamiast pozwolić nadpisać istniejący PIN.
            Krok = KrokLogowania.PodajPin;
            return Page();
        }

        Krok = KrokLogowania.UstawPin;

        if (Pin is null || !CzteryCyfry(Pin))
        {
            Blad = "PIN to dokładnie 4 cyfry.";
            return Page();
        }

        if (Pin != PinPotwierdzenie)
        {
            Blad = "PIN-y nie są takie same.";
            return Page();
        }

        tokenService.SetPin(wiersz.Id, Pin);
        await ZalogujAsync(wiersz.Id);
        return RedirectToPage("/Vote/Index");
    }

    public async Task<IActionResult> OnPostZalogujAsync()
    {
        var wiersz = ZnajdzToken();
        if (wiersz is null)
            return Page();

        if (wiersz.PinHash is null)
        {
            Krok = KrokLogowania.UstawPin;
            return Page();
        }

        Krok = KrokLogowania.PodajPin;

        if (!rateLimiter.PozwolNaProbe(wiersz.Id))
        {
            Blad = "Zbyt wiele prób. Spróbuj ponownie za kilka minut.";
            return Page();
        }

        if (Pin is null || !tokenService.VerifyPin(wiersz, Pin))
        {
            rateLimiter.ZgloszNieudanaProbe(wiersz.Id);
            Blad = "Nieprawidłowy PIN.";
            return Page();
        }

        rateLimiter.ZgloszUdanaProbe(wiersz.Id);
        await ZalogujAsync(wiersz.Id);
        return RedirectToPage("/Vote/Index");
    }

    private TokenRow? ZnajdzToken()
    {
        if (string.IsNullOrWhiteSpace(Token))
        {
            Blad = "Sesja logowania wygasła, zacznij od nowa.";
            Krok = KrokLogowania.WprowadzToken;
            return null;
        }

        var wiersz = tokenService.FindByRawToken(Token);
        if (wiersz is null || !wiersz.MozeSieLogowac)
        {
            Blad = "Nieprawidłowy token.";
            Krok = KrokLogowania.WprowadzToken;
            Token = null;
            return null;
        }

        return wiersz;
    }

    private async Task ZalogujAsync(string tokenId)
    {
        var tozsamosc = new ClaimsIdentity(CookieAuthenticationDefaults.AuthenticationScheme);
        tozsamosc.AddClaim(new Claim("token_id", tokenId));
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(tozsamosc));
    }

    private static bool CzteryCyfry(string s) => s.Length == 4 && s.All(char.IsAsciiDigit);
}
