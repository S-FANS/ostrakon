using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Vote;

[Authorize]
public class DoneModel : PageModel
{
    public string? Kod { get; set; }

    // Kod przychodzi z TempData (zaszyfrowane ciasteczko jednorazowe), nie z adresu —
    // patrz Vote/Index OnPostGlosuj. Po odświeżeniu strony kodu już nie ma, tak jak
    // kartki nie da się wyjąć z urny drugi raz.
    public void OnGet()
    {
        Kod = TempData["Kod"] as string;
    }
}
