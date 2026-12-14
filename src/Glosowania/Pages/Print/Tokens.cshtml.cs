using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using QRCoder;

namespace Glosowania.Pages.Print;

// Zabezpieczone konwencją AuthorizeFolder/AuthorizePage w Program.cs (polityka "Admin",
// osobny schemat cookie od logowania tokenem) — nie strona per-page [Authorize], bo to
// jedna z kilku stron admina chronionych tą samą polityką centralnie.
//
// Surowa wartość tokenu istnieje tylko w tej jednej odpowiedzi HTTP, zaraz po
// wygenerowaniu — baza trzyma wyłącznie jej HMAC (I3/sekcja 4). Nie da się jej
// odzyskać ani wyświetlić ponownie później, dokładnie jak z fizyczną kartą do głosowania.
public class TokensModel(TokenService tokenService, JednorazoweFormularze formularze, IConfiguration konfiguracja) : PageModel
{
    public List<KartaDoWydruku> WygenerowaneKarty { get; private set; } = [];

    // Tekst wspólny dla wszystkich kartek (sekcja "Kartka" w appsettings.json).
    public string AdresStrony => konfiguracja["Kartka:AdresStrony"] ?? "https://glosowanie.fans.org.pl";
    public string? WifiNazwa => konfiguracja["Kartka:WifiNazwa"];
    public string? WifiHaslo => konfiguracja["Kartka:WifiHaslo"];

    // QR koduje DANE SIECI WIFI (format "WIFI:T:WPA;S:...;P:...;;") — telefon po zeskanowaniu
    // od razu łączy się z siecią, a captive portal (Etap 7) sam otwiera stronę głosowania.
    // Jest identyczny na każdej kartce, więc wystarczy narysować go raz. Celowo NIE zawiera
    // tokenu: zdjęcie kartki "dla pamięci" zdradzałoby token komuś, kto zeskanuje je
    // z ekranu. Token osoba przepisuje ręcznie z kartki. Hasło WiFi i tak jest wydrukowane
    // jawnie obok, więc QR nie ujawnia niczego ponad to (sekcja 10).
    // Bez skonfigurowanej sieci QR wraca do adresu strony.
    public string QrSvg { get; private set; } = "";
    public string IdFormularza { get; private set; } = "";
    public Dictionary<string, int> Pula { get; private set; } = [];

    public void OnGet() => Przygotuj();

    private void Przygotuj()
    {
        IdFormularza = formularze.Wydaj();
        Pula = tokenService.CountByStatus();
    }

    public IActionResult OnPost(int liczbaTokenow, string? idFormularza, string typ = "issued")
    {
        Przygotuj();

        // Drugie wysłanie tego samego formularza (podwójne kliknięcie, "wyślij ponownie"
        // po odświeżeniu) NIE generuje drugiej puli — patrz JednorazoweFormularze.
        if (!formularze.Zuzyj(idFormularza))
        {
            ModelState.AddModelError(string.Empty,
                "Ten formularz został już wysłany — druga pula NIE została wygenerowana. " +
                "Jeśli chcesz wygenerować kolejną pulę, wypełnij formularz ponownie.");
            return Page();
        }

        if (liczbaTokenow is < 1 or > 500)
        {
            ModelState.AddModelError(string.Empty, "Podaj liczbę tokenów od 1 do 500.");
            return Page();
        }

        if (typ is not ("issued" or "reserve"))
        {
            ModelState.AddModelError(string.Empty, "Nieznany typ puli.");
            return Page();
        }

        var wygenerowane = tokenService.GenerateTokenPool(liczbaTokenow, typ);
        WygenerowaneKarty = wygenerowane.Select(t => new KartaDoWydruku(t.RawToken)).ToList();
        QrSvg = NarysujQr(TrescQr());
        Pula = tokenService.CountByStatus();
        return Page();
    }

    private string TrescQr()
    {
        if (string.IsNullOrEmpty(WifiNazwa))
            return AdresStrony;

        // PayloadGenerator.WiFi sam escapuje znaki specjalne formatu (\ ; , : ").
        var wifi = new PayloadGenerator.WiFi(
            WifiNazwa,
            WifiHaslo ?? "",
            string.IsNullOrEmpty(WifiHaslo)
                ? PayloadGenerator.WiFi.Authentication.nopass
                : PayloadGenerator.WiFi.Authentication.WPA);
        return wifi.ToString();
    }

    private static string NarysujQr(string tresc)
    {
        using var generator = new QRCodeGenerator();
        using var dane = generator.CreateQrCode(tresc, QRCodeGenerator.ECCLevel.Q);
        var svg = new SvgQRCode(dane);
        return svg.GetGraphic(5);
    }

    public sealed record KartaDoWydruku(string RawToken);
}
