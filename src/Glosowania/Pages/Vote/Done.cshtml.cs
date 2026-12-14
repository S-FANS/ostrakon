using Glosowania.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Vote;

[Authorize]
public class DoneModel(VotingService votingService) : PageModel
{
    public string? Kod { get; set; }

    // Punkt odniesienia dla automatycznego odświeżania (_Odswiezanie.cshtml).
    public string StanOtwartych { get; private set; } = "";

    // Kod przychodzi z TempData (zaszyfrowane ciasteczko jednorazowe), nie z adresu —
    // patrz Vote/Index OnPostGlosuj. Po odświeżeniu strony kodu już nie ma, tak jak
    // kartki nie da się wyjąć z urny drugi raz. Dlatego przy pokazanym kodzie strona
    // NIGDY nie przeładowuje się sama (tryb Kod) — tylko informuje o nowym głosowaniu.
    public void OnGet()
    {
        Kod = TempData["Kod"] as string;
        StanOtwartych = votingService.OtwarteGlosowaniaStan();
    }
}
