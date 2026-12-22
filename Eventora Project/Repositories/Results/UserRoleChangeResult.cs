namespace Eventora_Project.Repositories.Results
{
    public enum UserRoleChangeOutcome
    {
        Succeeded,
        NotFound,
        InvalidRole,
        AlreadyInRole,
        SelfDemotionBlocked,
        LastAdminBlocked,
        IdentityFailure,
        ConcurrencyConflict
    }

    public sealed record UserRoleChangeResult(UserRoleChangeOutcome Outcome, string Message);
}
