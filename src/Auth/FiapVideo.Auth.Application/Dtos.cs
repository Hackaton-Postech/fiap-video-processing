using System.Diagnostics.CodeAnalysis;
namespace FiapVideo.Auth.Application;

[ExcludeFromCodeCoverage]
public record RegistrarRequest(string Nome, string Email, string Senha);

[ExcludeFromCodeCoverage]
public record LoginRequest(string Email, string Senha);

[ExcludeFromCodeCoverage]
public record UsuarioResponse(Guid Id, string Nome, string Email);

[ExcludeFromCodeCoverage]
public record TokenResponse(string Token, DateTime ExpiraEmUtc);
