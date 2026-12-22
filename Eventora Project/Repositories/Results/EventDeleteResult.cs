namespace Eventora_Project.Repositories.Results
{
    public enum EventDeleteOutcome
    {
        Deleted,
        NotFound,
        HasRegistrations
    }

    public sealed record EventDeleteResult(EventDeleteOutcome Outcome, string? Title)
    {
        public bool Deleted => Outcome == EventDeleteOutcome.Deleted;
    }
}
