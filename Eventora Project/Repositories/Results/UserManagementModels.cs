namespace Eventora_Project.Repositories.Results
{
    public sealed record UserManagementListItem(
        string UserId,
        string FullName,
        string Email,
        string? StudentId,
        IReadOnlyList<string> Roles,
        string AccountStatus,
        bool EmailConfirmed);

    public sealed record UserManagementPageResult(
        IReadOnlyList<UserManagementListItem> Items,
        int Page,
        int PageSize,
        int TotalCount,
        int TotalPages);

    public sealed record UserOwnedEventItem(
        int EventId,
        string Title,
        DateTime EventDate,
        string Status);

    public sealed record UserRegistrationItem(
        int RegistrationId,
        int EventId,
        string EventTitle,
        DateTime RegisteredAt,
        string Status);

    public sealed record UserManagementDetail(
        string UserId,
        string FullName,
        string Email,
        string? StudentId,
        IReadOnlyList<string> Roles,
        string AccountStatus,
        bool EmailConfirmed,
        int TotalEventsOwned,
        int TotalRegistrations,
        IReadOnlyList<UserOwnedEventItem> RecentEvents,
        IReadOnlyList<UserRegistrationItem> RecentRegistrations);
}
