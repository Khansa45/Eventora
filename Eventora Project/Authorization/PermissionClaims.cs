namespace Eventora_Project.Authorization
{
    public static class PermissionClaims
    {
        public const string PermissionType = "permission";

        public const string CanApproveEvents = "CanApproveEvents";
        public const string CanDeleteEvents = "CanDeleteEvents";
        public const string CanManageCategories = "CanManageCategories";
        public const string CanManageUsers = "CanManageUsers";

        public const string CanViewRegistrations = "CanViewRegistrations";

        public static readonly string[] All =
        {
            CanApproveEvents,
            CanDeleteEvents,
            CanManageCategories,
            CanManageUsers,
            CanViewRegistrations
        };
    }

    public static class AuthorizationPolicies
    {
        public const string CanApproveEvents = "CanApproveEvents";
        public const string CanDeleteEvents = "CanDeleteEvents";
        public const string CanManageCategories = "CanManageCategories";
        public const string CanManageUsers = "CanManageUsers";
        public const string CanViewRegistrations = "CanViewRegistrations";
    }
}

