namespace Glosowania.Domain;

public sealed record Option(string Id, string VotingId, string Label, int SortOrder);
