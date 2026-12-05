using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using NSubstitute;
using RegistrationCoreService.DTOs;
using RegistrationCoreService.Models;
using RegistrationCoreService.Repositories;
using RegistrationCoreService.Services;
using TUnit.Core;

namespace RegistrationCoreService.Tests;

public class UserServiceTests
{
    private static (UserService Sut, IUserRepository Repository, ITokenService Tokens,
        IPasswordHasher<User> Hasher) CreateSut()
    {
        var repository = Substitute.For<IUserRepository>();
        var tokens = Substitute.For<ITokenService>();
        var hasher = Substitute.For<IPasswordHasher<User>>();
        var logger = Substitute.For<ILogger<UserService>>();
        tokens.Generate(Arg.Any<User>()).Returns(new TokenResult("test-jwt", 60));
        hasher.HashPassword(Arg.Any<User>(), Arg.Any<string>()).Returns("hashed-password");
        hasher.VerifyHashedPassword(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(PasswordVerificationResult.Success);
        return (new UserService(repository, tokens, hasher, logger), repository, tokens, hasher);
    }

    private static User NewUser(int id = 7) => new()
    {
        Id = id,
        Username = "alice",
        Email = "alice@example.com",
        PasswordHash = "hashed-password",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    [Test]
    public async Task RegisterAsync_CreatesUserWithHashedPasswordAndReturnsToken()
    {
        var (sut, repository, tokens, hasher) = CreateSut();
        repository.ExistsWithUsernameAsync("alice").Returns(false);
        repository.ExistsWithEmailAsync("alice@example.com").Returns(false);
        repository.AddAsync(Arg.Any<User>()).Returns(call =>
        {
            var user = call.Arg<User>(); user.Id = 7; return user;
        });

        var result = await sut.RegisterAsync(new RegisterRequest
        { Username = "alice", Email = "alice@example.com", Password = "secret1" });

        await Assert.That(result.Token).IsEqualTo("test-jwt");
        await Assert.That(result.User.Id).IsEqualTo(7);
        await Assert.That(result.User.Username).IsEqualTo("alice");
        await repository.Received(1).AddAsync(Arg.Is<User>(u => u.PasswordHash == "hashed-password"));
        hasher.Received(1).HashPassword(Arg.Any<User>(), "secret1");
        tokens.Received(1).Generate(Arg.Any<User>());
    }

    [Test]
    public async Task RegisterAsync_WhenUsernameExists_ThrowsAndDoesNotInsert()
    {
        var (sut, repository, _, _) = CreateSut();
        repository.ExistsWithUsernameAsync("alice").Returns(true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.RegisterAsync(new RegisterRequest
        { Username = "alice", Email = "alice@example.com", Password = "secret1" }));

        await repository.DidNotReceive().AddAsync(Arg.Any<User>());
    }

    [Test]
    public async Task RegisterAsync_WhenEmailExists_ThrowsAndDoesNotInsert()
    {
        var (sut, repository, _, _) = CreateSut();
        repository.ExistsWithUsernameAsync("alice").Returns(false);
        repository.ExistsWithEmailAsync("alice@example.com").Returns(true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.RegisterAsync(new RegisterRequest
        { Username = "alice", Email = "alice@example.com", Password = "secret1" }));
        await repository.DidNotReceive().AddAsync(Arg.Any<User>());
    }

    [Test]
    public async Task LoginAsync_WithValidCredentials_ReturnsUserAndToken()
    {
        var (sut, repository, _, hasher) = CreateSut();
        repository.GetByUsernameOrEmailAsync("alice").Returns(NewUser());

        var result = await sut.LoginAsync(new LoginRequest { UsernameOrEmail = "alice", Password = "secret1" });

        await Assert.That(result.Token).IsEqualTo("test-jwt");
        await Assert.That(result.User.Email).IsEqualTo("alice@example.com");
        hasher.Received(1).VerifyHashedPassword(Arg.Any<User>(), "hashed-password", "secret1");
    }

    [Test]
    public async Task LoginAsync_WhenUserDoesNotExist_ThrowsUnauthorized()
    {
        var (sut, repository, _, _) = CreateSut();
        repository.GetByUsernameOrEmailAsync("missing").Returns((User?)null);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => sut.LoginAsync(
            new LoginRequest { UsernameOrEmail = "missing", Password = "secret1" }));
    }

    [Test]
    public async Task LoginAsync_WhenPasswordIsWrong_ThrowsUnauthorized()
    {
        var (sut, repository, _, hasher) = CreateSut();
        repository.GetByUsernameOrEmailAsync("alice").Returns(NewUser());
        hasher.VerifyHashedPassword(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(PasswordVerificationResult.Failed);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => sut.LoginAsync(
            new LoginRequest { UsernameOrEmail = "alice", Password = "wrong-password" }));
    }

    [Test]
    public async Task GetByIdAsync_WhenUserExists_MapsPublicFieldsOnly()
    {
        var (sut, repository, _, _) = CreateSut();
        repository.GetByIdAsync(7).Returns(NewUser());

        var result = await sut.GetByIdAsync(7);

        await Assert.That(result.Id).IsEqualTo(7);
        await Assert.That(result.Username).IsEqualTo("alice");
        await Assert.That(result.Email).IsEqualTo("alice@example.com");
    }

    [Test]
    public async Task GetByIdAsync_WhenMissing_ThrowsNotFound()
    {
        var (sut, repository, _, _) = CreateSut();
        repository.GetByIdAsync(404).Returns((User?)null);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => sut.GetByIdAsync(404));
    }

    [Test]
    public async Task UpdateAsync_WhenUserExists_UpdatesRequestedFields()
    {
        var (sut, repository, _, hasher) = CreateSut();
        repository.GetByIdAsync(7).Returns(NewUser());
        repository.ExistsWithUsernameAsync("alice2").Returns(false);
        repository.ExistsWithEmailAsync("alice2@example.com").Returns(false);
        repository.UpdateAsync(Arg.Any<User>()).Returns(call => call.Arg<User>());

        var result = await sut.UpdateAsync(7, new UpdateUserRequest
        { Username = "alice2", Email = "alice2@example.com", Password = "newpass1" });

        await Assert.That(result.Username).IsEqualTo("alice2");
        await Assert.That(result.Email).IsEqualTo("alice2@example.com");
        hasher.Received(1).HashPassword(Arg.Any<User>(), "newpass1");
        await repository.Received(1).UpdateAsync(Arg.Is<User>(u => u.PasswordHash == "hashed-password"));
    }

    [Test]
    public async Task UpdateAsync_WhenUserMissing_ThrowsNotFound()
    {
        var (sut, repository, _, _) = CreateSut();
        repository.GetByIdAsync(404).Returns((User?)null);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => sut.UpdateAsync(404,
            new UpdateUserRequest { Username = "alice2" }));
    }

    [Test]
    public async Task DeleteAsync_DelegatesToRepository()
    {
        var (sut, repository, _, _) = CreateSut();
        repository.DeleteAsync(7).Returns(true);
        var deleted = await sut.DeleteAsync(7);
        await Assert.That(deleted).IsTrue();
        await repository.Received(1).DeleteAsync(7);
    }

    private static ClaimsPrincipal Principal(params Claim[] claims)
        => new(new ClaimsIdentity(claims, "Test"));

    [Test]
    public async Task GetOrCreateFromPrincipalAsync_WithLocalNumericSubject_ReturnsExistingUser()
    {
        var (sut, repository, _, _) = CreateSut();
        repository.GetByIdAsync(7).Returns(NewUser());

        var result = await sut.GetOrCreateFromPrincipalAsync(
            Principal(new Claim(ClaimTypes.NameIdentifier, "7")));

        await Assert.That(result.Id).IsEqualTo(7);
        await repository.Received(1).GetByIdAsync(7);
        await repository.DidNotReceive().AddAsync(Arg.Any<User>());
    }

    [Test]
    public async Task GetOrCreateFromPrincipalAsync_WhenSubjectIsLinked_ReturnsLinkedUser()
    {
        var (sut, repository, _, _) = CreateSut();
        var linked = NewUser();
        linked.KeycloakSubject = "kc-subject";
        repository.GetByKeycloakSubjectAsync("kc-subject").Returns(linked);

        var result = await sut.GetOrCreateFromPrincipalAsync(Principal(
            new Claim("sub", "kc-subject"),
            new Claim("preferred_username", "alice"),
            new Claim("email", "alice@example.com")));

        await Assert.That(result.Id).IsEqualTo(7);
        await repository.DidNotReceive().AddAsync(Arg.Any<User>());
    }

    [Test]
    public async Task GetOrCreateFromPrincipalAsync_WhenVerifiedEmailMatches_LinksExistingUser()
    {
        var (sut, repository, _, _) = CreateSut();
        var existing = NewUser();
        repository.GetByKeycloakSubjectAsync("kc-subject").Returns((User?)null);
        repository.GetByEmailAsync("alice@example.com").Returns(existing);
        repository.UpdateAsync(Arg.Any<User>()).Returns(call => call.Arg<User>());

        var result = await sut.GetOrCreateFromPrincipalAsync(Principal(
            new Claim("sub", "kc-subject"),
            new Claim("email", "alice@example.com"),
            new Claim("email_verified", "true"),
            new Claim("preferred_username", "alice")));

        await Assert.That(result.Id).IsEqualTo(7);
        await repository.Received(1).UpdateAsync(
            Arg.Is<User>(u => u.KeycloakSubject == "kc-subject"));
        await repository.DidNotReceive().AddAsync(Arg.Any<User>());
    }

    [Test]
    public async Task GetOrCreateFromPrincipalAsync_WhenNoMatch_ProvisionsLocalUser()
    {
        var (sut, repository, _, hasher) = CreateSut();
        repository.GetByKeycloakSubjectAsync("kc-subject").Returns((User?)null);
        repository.GetByEmailAsync("alice@example.com").Returns((User?)null);
        repository.GetByUsernameAsync("alice").Returns((User?)null);
        repository.AddAsync(Arg.Any<User>()).Returns(call =>
        {
            var user = call.Arg<User>();
            user.Id = 42;
            return user;
        });

        var result = await sut.GetOrCreateFromPrincipalAsync(Principal(
            new Claim("sub", "kc-subject"),
            new Claim("email", "alice@example.com"),
            new Claim("email_verified", "true"),
            new Claim("preferred_username", "alice")));

        await Assert.That(result.Id).IsEqualTo(42);
        await Assert.That(result.Username).IsEqualTo("alice");
        await Assert.That(result.Email).IsEqualTo("alice@example.com");
        await repository.Received(1).AddAsync(
            Arg.Is<User>(u => u.KeycloakSubject == "kc-subject" && u.Username == "alice"));
        hasher.Received(1).HashPassword(Arg.Any<User>(), Arg.Any<string>());
    }

    [Test]
    public async Task GetOrCreateFromPrincipalAsync_WithoutSubject_ThrowsUnauthorized()
    {
        var (sut, _, _, _) = CreateSut();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            sut.GetOrCreateFromPrincipalAsync(
                Principal(new Claim("preferred_username", "alice"))));
    }
}
