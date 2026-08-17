using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Vote;

[Authorize]
public class DoneModel : PageModel
{
    public string? Kod { get; set; }

    public void OnGet(string? kod)
    {
        Kod = kod;
    }
}
