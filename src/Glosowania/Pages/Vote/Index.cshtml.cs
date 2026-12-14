using Glosowania.Domain;
using Glosowania.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Vote;

// "Jeden ekran = jedna decyzja" (CLAUDE.md sekcja 9): gdy jest dokładnie jedno aktywne
// głosowanie, od razu pokazujemy kartę do głosowania, bez pośredniej listy do klikania.
//
// Krok potwierdzenia ("Twój wybór: … [Potwierdzam] [Zmień]") dzieje się W PRZEGLĄDARCE,
// na tej samej stronie — celowo bez osobnego żądania do serwera. Wcześniej wybór szedł
// niedopełnionym POST-em na stronę potwierdzenia, a jej odpowiedź zawierała etykietę
// wybranej opcji: długość zaszyfrowanej odpowiedzi ("Za" vs "Wstrzymuję się", różne
// nazwiska) zdradzała wybór komuś podsłuchującemu WiFi (sekcja 10). Teraz jedyne
// żądanie zależne od wyboru to końcowe, dopełnione do stałej długości OnPostGlosuj.
// Nie dodawaj z powrotem serwerowej strony potwierdzenia.
[Authorize]
public class IndexModel(VotingService votingService, BallotService ballotService, TokenService tokenService) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? VotingId { get; set; }

    [BindProperty]
    public List<string> Wybor { get; set; } = [];

    public List<VotingSummary> OtwarteGlosowania { get; private set; } = [];
    public Voting? WybraneGlosowanie { get; private set; }
    public List<Option> Opcje { get; private set; } = [];

    // Tylko dla typów z kartą osób (PersonList, SeatElection) — Opcje pogrupowane po trójkach (Za/Przeciw/
    // Wstrzymuję się na osobę), patrz KartaGlosowania.Grupa. Puste dla pozostałych typów.
    public List<(string Kandydat, List<Option> Wybory)> Kandydaci { get; private set; } = [];

    // Stan otwartych głosowań w chwili renderowania — punkt odniesienia dla automatycznego
    // odświeżania (_Odswiezanie.cshtml).
    public string StanOtwartych { get; private set; } = "";

    private string TokenId => User.FindFirst("token_id")!.Value;

    public async Task<IActionResult> OnGetAsync()
    {
        if (!tokenService.CzyMozeGlosowac(TokenId))
            return await WylogujAnulowanyAsync();

        // Stan PRZED listą: gdyby głosowanie otworzyło się pomiędzy, strona go nie pokaże,
        // ale strumień SSE od razu zgłosi różnicę i odświeży — w odwrotnej kolejności
        // taka zmiana mogłaby przepaść.
        StanOtwartych = votingService.OtwarteGlosowaniaStan();
        OtwarteGlosowania = votingService.ListOpenForToken(TokenId);

        var votingId = VotingId ?? (OtwarteGlosowania.Count == 1 ? OtwarteGlosowania[0].Id : null);

        if (votingId is not null)
        {
            var dane = votingService.Get(votingId);
            var wciazDostepne = dane is not null && OtwarteGlosowania.Any(v => v.Id == votingId);

            if (!wciazDostepne)
                return RedirectToPage();

            WybraneGlosowanie = dane!.Value.Voting;
            Opcje = dane.Value.Options;

            if (WybraneGlosowanie.Type.MaKarteOsob())
            {
                Kandydaci = Opcje
                    .Select((o, i) => (Opcja: o, Grupa: KartaGlosowania.Grupa(WybraneGlosowanie.Type, i)))
                    .GroupBy(x => x.Grupa)
                    .Select(g => (PersonListOptions.NazwaKandydata(g.First().Opcja.Label), g.Select(x => x.Opcja).ToList()))
                    .ToList();
            }
        }

        return Page();
    }

    // Oddanie głosu. Odpowiedź przy sukcesie jest identyczna niezależnie od wyboru (I8):
    // przekierowanie na stały adres /Vote/Done, a kod potwierdzenia (stała długość) jedzie
    // w zaszyfrowanym ciasteczku TempData — nie w adresie, żeby nie zostawał w historii
    // przeglądarki pożyczonego telefonu.
    public async Task<IActionResult> OnPostGlosujAsync()
    {
        var wynik = ballotService.CastVote(VotingId ?? "", TokenId, Wybor);

        switch (wynik.Result)
        {
            case CastVoteResult.Sukces:
                TempData["Kod"] = wynik.ConfirmationCode;
                return RedirectToPage("Done");
            case CastVoteResult.TokenNieaktywny:
                return await WylogujAnulowanyAsync();
            default:
                return RedirectToPage("Index");
        }
    }

    public async Task<IActionResult> OnPostWylogujAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToPage("/Index");
    }

    // Token anulowany przez komisję po zalogowaniu — ciasteczko jeszcze jest ważne,
    // ale token już nie uprawnia do głosowania (CastVote i tak odrzuci głos).
    private async Task<IActionResult> WylogujAnulowanyAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["Blad"] = "Ten token został anulowany przez komisję. Zgłoś się do komisji po nową kartę.";
        return RedirectToPage("/Index");
    }
}
