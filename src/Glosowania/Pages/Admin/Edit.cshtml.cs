using Glosowania.Domain;
using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Admin;

// Zabezpieczone konwencją AuthorizeFolder("/Admin", "Admin") w Program.cs.
// Generowanie opcji i walidacja konfiguracji żyją w VotingService.CreateDraft —
// ta strona tylko przekazuje formularz i pokazuje komunikat błędu.
public class EditModel(VotingService votingService) : PageModel
{
    [BindProperty]
    public string Title { get; set; } = "";

    [BindProperty]
    public string? Description { get; set; }

    [BindProperty]
    public string Type { get; set; } = "resolution";

    [BindProperty]
    public int MaxSelections { get; set; } = 1;

    [BindProperty]
    public string Threshold { get; set; } = "simple";

    [BindProperty]
    public double? ThresholdPercent { get; set; }

    [BindProperty]
    public string ThresholdBase { get; set; } = "valid_votes";

    [BindProperty]
    public bool ZOpcjaWstrzymujeSie { get; set; }

    [BindProperty]
    public string OptionLabels { get; set; } = "";

    public string? Blad { get; private set; }

    public void OnGet()
    {
    }

    public IActionResult OnPost()
    {
        // Model binding zamienia puste pole formularza na null (ConvertEmptyStringToNull),
        // nadpisując domyślne "". Przy uchwale pole opcji jest puste i pomijane.
        var wpisy = (OptionLabels ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        try
        {
            votingService.CreateDraft(
                (Title ?? "").Trim(),
                string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
                EnumMapping.ParseVotingType(Type),
                MaxSelections,
                EnumMapping.ParseThreshold(Threshold),
                ThresholdPercent,
                EnumMapping.ParseThresholdBase(ThresholdBase),
                wpisy,
                ZOpcjaWstrzymujeSie);
        }
        catch (ArgumentException ex) // także ArgumentOutOfRangeException z Parse* przy spreparowanym formularzu
        {
            Blad = ex.Message;
            return Page();
        }

        return RedirectToPage("Votings");
    }
}
