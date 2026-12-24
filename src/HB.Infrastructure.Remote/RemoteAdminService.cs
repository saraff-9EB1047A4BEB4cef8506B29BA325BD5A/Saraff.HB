using System.Text;
using System.Text.Json;
using HB.Application;
using HB.Contracts;

namespace HB.Infrastructure.Remote
{
    public sealed class RemoteAdminService : IHbAdminService
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly HttpClient _http;
        private readonly HbTokenProvider _tokens;

        public RemoteAdminService(HttpClient http, HbTokenProvider tokens)
        {
            _http = http;
            _tokens = tokens;
        }

        public async Task<IReadOnlyList<AdminSubjectDto>> GetUsersAsync() => await GetAsync<List<AdminSubjectDto>>("/api/admin/users").ConfigureAwait(false);

        public async Task<IReadOnlyList<AdminSubjectDto>> GetGroupsAsync() => await GetAsync<List<AdminSubjectDto>>("/api/admin/groups").ConfigureAwait(false);

        public async Task<IReadOnlyList<AdminMembershipDto>> GetMembershipsAsync() => await GetAsync<List<AdminMembershipDto>>("/api/admin/memberships").ConfigureAwait(false);

        public async Task<IReadOnlyList<AdminTablespaceDto>> GetTablespacesAsync() => await GetAsync<List<AdminTablespaceDto>>("/api/admin/tablespaces").ConfigureAwait(false);

        public async Task<IReadOnlyList<AdminAclDto>> GetAclAsync() => await GetAsync<List<AdminAclDto>>("/api/admin/acl").ConfigureAwait(false);

        public Task<AdminAclDto> GrantAclAsync(int subjectId, int objectId, int permissions)
            => PostAsync<AdminAclDto>("/api/admin/acl", new { subjectId, objectId, permissions });

        public Task RevokeAclAsync(int id) => DeleteAsync("/api/admin/acl/" + id);

        public Task<AdminSubjectDto> CreateUserAsync(string name, string password) => PostAsync<AdminSubjectDto>("/api/admin/users", new { name, password });

        public Task<AdminSubjectDto> CreateGroupAsync(string name) => PostAsync<AdminSubjectDto>("/api/admin/groups", new { name });

        public Task<AdminMembershipDto> AddMembershipAsync(int groupId, int subjectId)
            => PostAsync<AdminMembershipDto>("/api/admin/memberships", new { groupId, subjectId });

        public Task RemoveMembershipAsync(int id) => DeleteAsync("/api/admin/memberships/" + id);

        public Task RemoveSubjectAsync(int id) => DeleteAsync("/api/admin/subjects/" + id);

        public async Task ResetPasswordAsync(int id, string newPassword)
        {
            using var response = await SendAsync(
                HttpMethod.Post,
                "/api/admin/subjects/" + id + "/password",
                new { password = newPassword }).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }

        public Task<AdminTablespaceDto> CreateTablespaceAsync(string name) => PostAsync<AdminTablespaceDto>("/api/admin/tablespaces", new { name });

        public Task DeleteTablespaceAsync(int id) => DeleteAsync("/api/admin/tablespaces/" + id);

        private async Task<T> GetAsync<T>(string url)
        {
            using var response = await SendAsync(HttpMethod.Get, url).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(stream, Json).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Empty response.");
        }

        private async Task<T> PostAsync<T>(string url, object body)
        {
            using var response = await SendAsync(HttpMethod.Post, url, body).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(stream, Json).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Empty response.");
        }

        private async Task DeleteAsync(string url)
        {
            using var response = await SendAsync(HttpMethod.Delete, url).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }

        private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body = null)
        {
            return RemoteHttp.SendAsync(_http, _tokens, () =>
            {
                var request = new HttpRequestMessage(method, url);
                if (body is not null)
                {
                    request.Content = new StringContent(
                        JsonSerializer.Serialize(body, Json),
                        Encoding.UTF8,
                        "application/json");
                }

                return request;
            });
        }
    }
}
