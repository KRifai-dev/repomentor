namespace RepoMentor.Api.Contracts;

public sealed record ChunkCitationDto(string FilePath, int StartLine, int EndLine);