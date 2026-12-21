using RepoMentor.Api.Contracts;

namespace RepoMentor.Api.Services;

public sealed class AskService
{
    public Task<AskResponse> AskAsync(Contracts.AskRequest request)
        => Task.FromResult(new Contracts.AskResponse(string.Empty));
}