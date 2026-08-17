namespace Glosowania.Domain;

public sealed record Voting(
    string Id,
    string Title,
    string? Description,
    VotingType Type,
    int MaxSelections,
    bool AllowEmpty,
    Threshold Threshold,
    double? ThresholdPercent,
    ThresholdBase ThresholdBase,
    bool AbstainCountsInBase,
    string Status, // draft|open|closed|published — stan przepływu, nie warto go osobnym enumem: patrz EnumMapping
    int? EligibleCount);
