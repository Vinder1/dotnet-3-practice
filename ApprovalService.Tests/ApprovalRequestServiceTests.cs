using ApprovalService.DTOs;
using ApprovalService.Exceptions;
using ApprovalService.Models;
using ApprovalService.Repositories;
using ApprovalService.Services;
using Microsoft.Extensions.Logging;
using NSubstitute;
using TUnit.Core;

namespace ApprovalService.Tests;

public class ApprovalRequestServiceTests
{
    private static (ApprovalRequestService Sut, IApprovalRequestRepository Repository,
        IUserRepositoryClient Users) CreateSut()
    {
        var repository = Substitute.For<IApprovalRequestRepository>();
        var users = Substitute.For<IUserRepositoryClient>();
        var logger = Substitute.For<ILogger<ApprovalRequestService>>();
        repository.AddAsync(Arg.Any<ApprovalRequest>()).Returns(call =>
        { var entity = call.Arg<ApprovalRequest>(); entity.Id = 15; return entity; });
        repository.UpdateAsync(Arg.Any<ApprovalRequest>()).Returns(call => call.Arg<ApprovalRequest>());
        return (new ApprovalRequestService(repository, users, logger), repository, users);
    }

    private static ApprovalRequest PendingRequest(int requesterId = 10) => new()
    {
        Id = 15,
        Title = "Purchase laptop",
        Description = "For development",
        Status = ApprovalStatus.Pending,
        RequesterUserId = requesterId,
        RequesterUsername = "requester",
        RequesterEmail = "requester@example.com",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    [Test]
    public async Task CreateAsync_WhenRequesterExists_CreatesPendingRequest()
    {
        var (sut, repository, users) = CreateSut();
        users.GetUserAsync(10, "bearer-token", Arg.Any<CancellationToken>())
            .Returns(new User(10, "requester", "requester@example.com"));

        var result = await sut.CreateAsync(10, "bearer-token", new CreateApprovalRequest
        { Title = "Purchase laptop", Description = "For development" });

        await Assert.That(result.Id).IsEqualTo(15);
        await Assert.That(result.Status).IsEqualTo(ApprovalStatus.Pending);
        await Assert.That(result.RequesterUserId).IsEqualTo(10);
        await repository.Received(1).AddAsync(Arg.Is<ApprovalRequest>(r =>
            r.Title == "Purchase laptop" && r.RequesterEmail == "requester@example.com"));
    }

    [Test]
    public async Task CreateAsync_WhenRequesterDoesNotExist_ThrowsNotFound()
    {
        var (sut, repository, users) = CreateSut();
        users.GetUserAsync(10, "token", Arg.Any<CancellationToken>()).Returns((User?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => sut.CreateAsync(10, "token",
            new CreateApprovalRequest { Title = "Request" }));
        await repository.DidNotReceive().AddAsync(Arg.Any<ApprovalRequest>());
    }

    [Test]
    public async Task GetAsync_MapsRepositoryResults()
    {
        var (sut, repository, _) = CreateSut();
        repository.GetAllAsync(Arg.Any<ApprovalStatus?>(), Arg.Any<int?>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>())
            .Returns(new[] { PendingRequest() });

        var result = await sut.GetAsync(new FilterApprovalRequestsRequest());

        await Assert.That(result.Count).IsEqualTo(1);
        await Assert.That(result.First().Title).IsEqualTo("Purchase laptop");
    }

    [Test]
    public async Task GetByIdAsync_WhenMissing_ThrowsNotFound()
    {
        var (sut, repository, _) = CreateSut();
        repository.GetByIdAsync(404).Returns((ApprovalRequest?)null);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => sut.GetByIdAsync(404));
    }

    [Test]
    public async Task UpdateAsync_WhenOwnerAndPending_UpdatesFields()
    {
        var (sut, repository, _) = CreateSut();
        repository.GetByIdAsync(15).Returns(PendingRequest());

        var result = await sut.UpdateAsync(15, 10,
            new UpdateApprovalRequest { Title = "Updated title", Description = "Updated details" });

        await Assert.That(result.Title).IsEqualTo("Updated title");
        await Assert.That(result.Description).IsEqualTo("Updated details");
        await repository.Received(1).UpdateAsync(Arg.Is<ApprovalRequest>(r => r.Title == "Updated title"));
    }

    [Test]
    public async Task UpdateAsync_WhenNotOwner_ThrowsForbidden()
    {
        var (sut, repository, _) = CreateSut();
        repository.GetByIdAsync(15).Returns(PendingRequest(requesterId: 10));

        await Assert.ThrowsAsync<ForbiddenException>(() => sut.UpdateAsync(15, 99,
            new UpdateApprovalRequest { Title = "Updated title" }));
        await repository.DidNotReceive().UpdateAsync(Arg.Any<ApprovalRequest>());
    }

    [Test]
    public async Task UpdateAsync_WhenAlreadyDecided_ThrowsInvalidOperation()
    {
        var (sut, repository, _) = CreateSut();
        var entity = PendingRequest(); entity.Status = ApprovalStatus.Approved;
        repository.GetByIdAsync(15).Returns(entity);

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.UpdateAsync(15, 10,
            new UpdateApprovalRequest { Title = "Updated title" }));
        await repository.DidNotReceive().UpdateAsync(Arg.Any<ApprovalRequest>());
    }

    [Test]
    public async Task ApproveAsync_WhenValid_SetsDecisionMetadata()
    {
        var (sut, repository, _) = CreateSut();
        repository.GetByIdAsync(15).Returns(PendingRequest());

        var result = await sut.ApproveAsync(15, 20, new DecisionRequest { Comment = "Looks good" });

        await Assert.That(result.Status).IsEqualTo(ApprovalStatus.Approved);
        await Assert.That(result.DecidedByUserId).IsEqualTo(20);
        await Assert.That(result.DecisionComment).IsEqualTo("Looks good");
        await Assert.That(result.DecidedAt).IsNotNull();
        await repository.Received(1).UpdateAsync(Arg.Is<ApprovalRequest>(r => r.Status == ApprovalStatus.Approved));
    }

    [Test]
    public async Task RejectAsync_WhenValid_SetsRejectedStatus()
    {
        var (sut, repository, _) = CreateSut();
        repository.GetByIdAsync(15).Returns(PendingRequest());

        var result = await sut.RejectAsync(15, 20, new DecisionRequest { Comment = "Insufficient details" });

        await Assert.That(result.Status).IsEqualTo(ApprovalStatus.Rejected);
        await Assert.That(result.DecisionComment).IsEqualTo("Insufficient details");
    }

    [Test]
    public async Task DecideAsync_WhenRequesterDecidesOwnRequest_ThrowsForbidden()
    {
        var (sut, repository, _) = CreateSut();
        repository.GetByIdAsync(15).Returns(PendingRequest(requesterId: 10));

        await Assert.ThrowsAsync<ForbiddenException>(() => sut.ApproveAsync(15, 10, new DecisionRequest()));
        await repository.DidNotReceive().UpdateAsync(Arg.Any<ApprovalRequest>());
    }

    [Test]
    public async Task DecideAsync_WhenAlreadyDecided_ThrowsInvalidOperation()
    {
        var (sut, repository, _) = CreateSut();
        var entity = PendingRequest(); entity.Status = ApprovalStatus.Rejected;
        repository.GetByIdAsync(15).Returns(entity);

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.ApproveAsync(15, 20, new DecisionRequest()));
        await repository.DidNotReceive().UpdateAsync(Arg.Any<ApprovalRequest>());
    }

    [Test]
    public async Task DeleteAsync_WhenOwner_DeletesRequest()
    {
        var (sut, repository, _) = CreateSut();
        repository.GetByIdAsync(15).Returns(PendingRequest());
        repository.DeleteAsync(15).Returns(true);

        var deleted = await sut.DeleteAsync(15, 10);

        await Assert.That(deleted).IsTrue();
        await repository.Received(1).DeleteAsync(15);
    }

    [Test]
    public async Task DeleteAsync_WhenNotOwner_ThrowsForbidden()
    {
        var (sut, repository, _) = CreateSut();
        repository.GetByIdAsync(15).Returns(PendingRequest());

        await Assert.ThrowsAsync<ForbiddenException>(() => sut.DeleteAsync(15, 99));
        await repository.DidNotReceive().DeleteAsync(15);
    }
}
