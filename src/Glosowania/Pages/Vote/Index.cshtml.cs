using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Vote;

// Placeholder na czas Etapu 2 — właściwy ekran wyboru/głosowania powstaje w Etapie 3.
// Istnieje teraz głównie po to, żeby zamknąć pętlę logowania: [Authorize] dowodzi,
// że ciasteczko z tokenem rzeczywiście działa, i pozwala się wylogować i zalogować ponownie.
[Authorize]
public class IndexModel : PageModel
{
    public string? TokenId => User.FindFirst("token_id")?.Value;

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostWylogujAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToPage("/Index");
    }
}
