using ReadingTracker.Api.Domain.Entities;
using ReadingTracker.Api.Domain.Enums;
using ReadingTracker.Api.Domain.Exceptions;
using ReadingTracker.Api.DTOs;
using ReadingTracker.Api.Services;
using ReadingTracker.Tests.Fakes;

namespace ReadingTracker.Tests.Services;

public class GoalServiceTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly FakeGoalRepository _goalRepo = new();
    private readonly FakeReadingRepository _readingRepo = new();
    // Outubro de 2026 -> restam 3 meses (Out, Nov, Dez)
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 10, 15, 0, 0, 0, TimeSpan.Zero));
    private readonly GoalService _sut;

    public GoalServiceTests()
    {
        _sut = new GoalService(_goalRepo, _readingRepo, _timeProvider);
    }

    [Fact]
    public async Task CreateAsync_ValidGoal_CalculatesProgressAndMonthlyAverage()
    {
        // 3 livros concluídos em 2026 de uma meta de 12 -> faltam 9 livros em 3 meses = 3.0/mês
        for (int i = 0; i < 3; i++)
        {
            _readingRepo.Items.Add(new Reading
            {
                UserId = _userId,
                BookId = Guid.NewGuid(),
                Status = ReadingStatus.Lido,
                FinishedAt = new DateOnly(2026, i + 1, 10)
            });
        }

        var result = await _sut.CreateAsync(_userId, new CreateGoalRequest(2026, 12));

        Assert.Equal(2026, result.Year);
        Assert.Equal(12, result.TargetBooks);
        Assert.Equal(3, result.CompletedBooks);
        Assert.Equal(25.0m, result.CompletionPercentage);
        Assert.Equal(9, result.RemainingBooks);
        Assert.Equal(3, result.RemainingMonths);
        Assert.Equal(3.0m, result.RequiredMonthlyAverage);
    }


    [Fact]
    public async Task CreateAsync_DuplicateYearGoal_ThrowsConflictAppException()
    {
        await _sut.CreateAsync(_userId, new CreateGoalRequest(2026, 10));

        await Assert.ThrowsAsync<ConflictAppException>(() =>
            _sut.CreateAsync(_userId, new CreateGoalRequest(2026, 15)));
    }

    [Fact]
    public async Task GetProgressAsync_GoalNotFound_ThrowsNotFoundAppException()
    {
        await Assert.ThrowsAsync<NotFoundAppException>(() =>
            _sut.GetProgressAsync(_userId, 2026));
    }

    [Fact]
    public async Task UpdateAsync_ExistingGoal_UpdatesTargetAndRecalculates()
    {
        await _sut.CreateAsync(_userId, new CreateGoalRequest(2026, 20));

        var updated = await _sut.UpdateAsync(_userId, 2026, new UpdateGoalRequest(10));

        Assert.Equal(10, updated.TargetBooks);
        Assert.Equal(10, updated.RemainingBooks);
    }
}
