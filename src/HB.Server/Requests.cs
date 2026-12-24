namespace HB.Server
{
    public sealed class CreateUserRequest
    {
        public string Name { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public sealed class CreateGroupRequest
    {
        public string Name { get; set; } = string.Empty;
    }

    public sealed class ResetPasswordRequest
    {
        public string Password { get; set; } = string.Empty;
    }

    public sealed class ChangePasswordRequest
    {
        public string CurrentPassword { get; set; } = string.Empty;

        public string NewPassword { get; set; } = string.Empty;
    }

    public sealed class RefreshRequest
    {
        public string RefreshToken { get; set; } = string.Empty;
    }

    public sealed class AddMembershipRequest
    {
        public int GroupId { get; set; }
        public int SubjectId { get; set; }
    }

    public sealed class CreateTablespaceRequest
    {
        public string Name { get; set; } = string.Empty;
    }

    public sealed class GrantAclRequest
    {
        public int SubjectId { get; set; }
        public int ObjectId { get; set; }
        public int Permissions { get; set; } = 1;
    }
}
