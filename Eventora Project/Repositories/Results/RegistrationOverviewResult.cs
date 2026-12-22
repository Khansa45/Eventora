namespace Eventora_Project.Repositories.Results
{
    public sealed record RegistrationOverviewItem(
        int RegistrationId,
        string StudentName,
        DateTime RegisteredAt,
        string Status);

    public sealed record RegistrationOverviewPage(
        int EventId,
        int Page,
        int PageSize,
        int TotalCount,
        IReadOnlyList<RegistrationOverviewItem> Items);
}
