using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using QRCoder;

namespace Glosowania.Pages.Print;

// UWAGA: ta strona NIE jest jeszcze zabezpieczona logowaniem administratora —
// logowanie admina powstaje dopiero w Etapie 4 (CLAUDE.md sekcja 11). Do tego czasu
// dostęp do niej musi być ograniczony fizycznie (tylko na serwerze/w sieci lokalnej,
// pod nadzorem obsługi). Nie zostawiaj tego stanu po wdrożeniu Etapu 4 — dopisz [Authorize].
//
// Surowa wartość tokenu istnieje tylko w tej jednej odpowiedzi HTTP, zaraz po
// wygenerowaniu — baza trzyma wyłącznie jej HMAC (I3/sekcja 4). Nie da się jej
// odzyskać ani wyświetlić ponownie później, dokładnie jak z fizyczną kartą do głosowania.
public class TokensModel(TokenService tokenService) : PageModel
{
    public List<KartaDoWydruku> WygenerowaneKarty { get; private set; } = [];

    public void OnGet()
    {
    }

    public IActionResult OnPost(int liczbaTokenow)
    {
        if (liczbaTokenow is < 1 or > 500)
        {
            ModelState.AddModelError(string.Empty, "Podaj liczbę tokenów od 1 do 500.");
            return Page();
        }

        var wygenerowane = tokenService.GenerateTokenPool(liczbaTokenow);
        WygenerowaneKarty = wygenerowane.Select(t => new KartaDoWydruku(t.RawToken, NarysujQr(t.RawToken))).ToList();
        return Page();
    }

    private static string NarysujQr(string rawToken)
    {
        using var generator = new QRCodeGenerator();
        using var dane = generator.CreateQrCode(rawToken, QRCodeGenerator.ECCLevel.Q);
        var svg = new SvgQRCode(dane);
        return svg.GetGraphic(5);
    }

    public sealed record KartaDoWydruku(string RawToken, string QrSvg);
}
