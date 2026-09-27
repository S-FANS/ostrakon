namespace Glosowania.Domain;

// Konwersja enum <-> wartości TEXT zapisane w bazie (sekcja 6 DDL). Trzymane w jednym
// miejscu, żeby literały "single_choice"/"two_thirds"/itd. nie rozjechały się między
// warstwami przy zmianie nazwy enuma.
public static class EnumMapping
{
    public static string ToDb(this VotingType type) => type switch
    {
        VotingType.SingleChoice => "single_choice",
        VotingType.MultiChoice => "multi_choice",
        VotingType.Resolution => "resolution",
        VotingType.PersonList => "person_list",
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    public static VotingType ParseVotingType(string value) => value switch
    {
        "single_choice" => VotingType.SingleChoice,
        "multi_choice" => VotingType.MultiChoice,
        "resolution" => VotingType.Resolution,
        "person_list" => VotingType.PersonList,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Nieznany voting.type")
    };

    public static string ToDb(this Threshold threshold) => threshold switch
    {
        Threshold.Simple => "simple",
        Threshold.Absolute => "absolute",
        Threshold.TwoThirds => "two_thirds",
        Threshold.Custom => "custom",
        _ => throw new ArgumentOutOfRangeException(nameof(threshold))
    };

    public static Threshold ParseThreshold(string value) => value switch
    {
        "simple" => Threshold.Simple,
        "absolute" => Threshold.Absolute,
        "two_thirds" => Threshold.TwoThirds,
        "custom" => Threshold.Custom,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Nieznany voting.threshold")
    };

    public static string ToDb(this ThresholdBase thresholdBase) => thresholdBase switch
    {
        ThresholdBase.ValidVotes => "valid_votes",
        ThresholdBase.AllCast => "all_cast",
        ThresholdBase.Eligible => "eligible",
        _ => throw new ArgumentOutOfRangeException(nameof(thresholdBase))
    };

    public static ThresholdBase ParseThresholdBase(string value) => value switch
    {
        "valid_votes" => ThresholdBase.ValidVotes,
        "all_cast" => ThresholdBase.AllCast,
        "eligible" => ThresholdBase.Eligible,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Nieznany voting.threshold_base")
    };
}
