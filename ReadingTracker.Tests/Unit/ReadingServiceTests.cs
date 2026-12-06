using ReadingTracker.Api.Domain.Entities;
using ReadingTracker.Api.Domain.Enums;
using ReadingTracker.Api.Domain.Exceptions;
using ReadingTracker.Api.DTOs;
using ReadingTracker.Api.Infrastructure.Repositories;
using ReadingTracker.Api.Services;
using Xunit;

namespace ReadingTracker.Tests.Unit;

public class ReadingServiceTests
{
    // UT-01 - Transições válidas de status

    [Fact]
    public async Task UT01_PermitirTransicoesValidas()
    {
        // Arrange
        var leitura = CriarLeitura(ReadingStatus.QueroLer);

        var repositorio = new ReadingRepositoryFake(leitura);

        var service = new ReadingService(
            repositorio,
            new BookRepositoryFake(),
            new RelogioUnitario(10));

        // Act - QueroLer para Lendo
        var iniciada = await service.UpdateStatusAsync(
            leitura.UserId,
            leitura.Id,
            new UpdateReadingStatusRequest(
                ReadingStatus.Lendo,
                new DateOnly(2026, 3, 10),
                null));

        // Assert
        Assert.Equal(
            ReadingStatus.Lendo,
            iniciada.Status);

        Assert.Equal<DateOnly?>(
            new DateOnly(2026, 3, 10),
            iniciada.StartedAt);

        Assert.Null(iniciada.FinishedAt);

        // Act - Lendo para Lido
        var concluida = await service.UpdateStatusAsync(
            leitura.UserId,
            leitura.Id,
            new UpdateReadingStatusRequest(
                ReadingStatus.Lido,
                null,
                new DateOnly(2026, 3, 20)));

        // Assert
        Assert.Equal(
            ReadingStatus.Lido,
            concluida.Status);

        Assert.Equal<DateOnly?>(
            new DateOnly(2026, 3, 10),
            concluida.StartedAt);

        Assert.Equal<DateOnly?>(
            new DateOnly(2026, 3, 20),
            concluida.FinishedAt);

        Assert.Equal(2, repositorio.TotalSalvamentos);
    }


    // UT-01 - Transições inválidas de status

    [Theory]
    [InlineData(ReadingStatus.QueroLer, ReadingStatus.QueroLer)]
    [InlineData(ReadingStatus.QueroLer, ReadingStatus.Lido)]
    [InlineData(ReadingStatus.Lendo, ReadingStatus.QueroLer)]
    [InlineData(ReadingStatus.Lendo, ReadingStatus.Lendo)]
    [InlineData(ReadingStatus.Lido, ReadingStatus.QueroLer)]
    [InlineData(ReadingStatus.Lido, ReadingStatus.Lendo)]
    [InlineData(ReadingStatus.Lido, ReadingStatus.Lido)]
    public async Task UT01_ImpedirTransicoesInvalidas(
        ReadingStatus origem,
        ReadingStatus destino)
    {
        // Arrange
        var leitura = CriarLeitura(origem);

        var inicioOriginal = leitura.StartedAt;
        var terminoOriginal = leitura.FinishedAt;

        var repositorio = new ReadingRepositoryFake(leitura);

        var service = new ReadingService(
            repositorio,
            new BookRepositoryFake(),
            new RelogioUnitario(10));

        // Act
        var erro = await Assert.ThrowsAsync<
            ValidationRuleException>(() =>
                service.UpdateStatusAsync(
                    leitura.UserId,
                    leitura.Id,
                    new UpdateReadingStatusRequest(
                        destino,
                        new DateOnly(2026, 3, 10),
                        new DateOnly(2026, 3, 20))));

        // Assert
        Assert.Equal(400, erro.StatusCode);

        Assert.Equal("Status", erro.Field);

        Assert.Equal(origem, leitura.Status);

        Assert.Equal(inicioOriginal, leitura.StartedAt);

        Assert.Equal(terminoOriginal, leitura.FinishedAt);

        Assert.Equal(0, repositorio.TotalSalvamentos);
    }


    // UT-02 - Validar datas da leitura

    [Theory]
    [InlineData(null, false)]
    [InlineData("2026-03-05", false)]
    [InlineData("2026-03-10", true)]
    public async Task UT02_ValidarDatasDaLeitura(
        string? termino,
        bool permitido)
    {
        // Arrange
        var leitura = CriarLeitura(ReadingStatus.Lendo);

        var repositorio = new ReadingRepositoryFake(leitura);

        var service = new ReadingService(
            repositorio,
            new BookRepositoryFake(),
            new RelogioUnitario(10));

        DateOnly? dataTermino = termino == null
            ? null
            : DateOnly.ParseExact(termino, "yyyy-MM-dd");

        var request = new UpdateReadingStatusRequest(
            ReadingStatus.Lido,
            null,
            dataTermino);

        if (permitido)
        {
            // Act
            var resultado = await service.UpdateStatusAsync(
                leitura.UserId,
                leitura.Id,
                request);

            // Assert
            Assert.Equal(
                ReadingStatus.Lido,
                resultado.Status);

            Assert.Equal(
                dataTermino,
                resultado.FinishedAt);

            Assert.Equal(
                resultado.StartedAt,
                resultado.FinishedAt);

            Assert.Equal(
                1, repositorio.TotalSalvamentos);
        }
        else
        {
            // Act
            var erro = await Assert.ThrowsAsync<
                ValidationRuleException>(() =>
                    service.UpdateStatusAsync(
                        leitura.UserId,
                        leitura.Id,
                        request));

            // Assert
            Assert.Equal(400, erro.StatusCode);

            Assert.Equal("FinishedAt", erro.Field);

            Assert.Equal(
                ReadingStatus.Lendo,
                leitura.Status);

            Assert.Equal<DateOnly?>(
                new DateOnly(2026, 3, 10),
                leitura.StartedAt);

            Assert.Null(leitura.FinishedAt);

            Assert.Equal(
                0, repositorio.TotalSalvamentos);
        }
    }
    // UT-05 - Permitir alteração da data de início

    [Theory]
    [InlineData("2026-03-15", "2026-03-20")]
    [InlineData("2026-03-01", "2026-03-05")]
    [InlineData("2026-03-20", "2026-03-20")]
    public async Task UT05_PermitirAlteracaoDataInicio(
        string novoInicio, string termino)
    {
        // Arrange
        var leitura = CriarLeitura(ReadingStatus.Lendo);

        var repositorio = new ReadingRepositoryFake(leitura);

        var service = new ReadingService(
            repositorio,
            new BookRepositoryFake(),
            new RelogioUnitario(10));

        var dataInicio = DateOnly.ParseExact(
            novoInicio, "yyyy-MM-dd");

        var dataTermino = DateOnly.ParseExact(
            termino, "yyyy-MM-dd");

        // Act
        var resultado = await service.UpdateStatusAsync(
            leitura.UserId,
            leitura.Id,
            new UpdateReadingStatusRequest(
                ReadingStatus.Lido,
                dataInicio,
                dataTermino));

        // Assert
        Assert.Equal(ReadingStatus.Lido, resultado.Status);

        Assert.Equal<DateOnly?>(
            dataInicio, resultado.StartedAt);

        Assert.Equal<DateOnly?>(
            dataTermino, resultado.FinishedAt);

        Assert.Equal(1, repositorio.TotalSalvamentos);
    }


    // UT-06 - Impedir alteração com datas inválidas

    [Theory]
    [InlineData("2026-03-25", "2026-03-20")]
    [InlineData("2026-03-15", null)]
    public async Task UT06_ImpedirAlteracaoComDatasInvalidas(
        string novoInicio, string? termino)
    {
        // Arrange
        var leitura = CriarLeitura(ReadingStatus.Lendo);

        var repositorio = new ReadingRepositoryFake(leitura);

        var service = new ReadingService(
            repositorio,
            new BookRepositoryFake(),
            new RelogioUnitario(10));

        var dataInicio = DateOnly.ParseExact(
            novoInicio, "yyyy-MM-dd");

        DateOnly? dataTermino = termino == null
            ? null
            : DateOnly.ParseExact(termino, "yyyy-MM-dd");

        // Act
        var erro = await Assert.ThrowsAsync<
            ValidationRuleException>(() =>
                service.UpdateStatusAsync(
                    leitura.UserId,
                    leitura.Id,
                    new UpdateReadingStatusRequest(
                        ReadingStatus.Lido,
                        dataInicio,
                        dataTermino)));

        // Assert
        Assert.Equal(400, erro.StatusCode);

        Assert.Equal("FinishedAt", erro.Field);

        Assert.Equal(
            ReadingStatus.Lendo, leitura.Status);

        Assert.Equal<DateOnly?>(
            new DateOnly(2026, 3, 10),
            leitura.StartedAt);

        Assert.Null(leitura.FinishedAt);

        Assert.Equal(0, repositorio.TotalSalvamentos);
    }

    // Criar dados para os testes

    private static Reading CriarLeitura(
        ReadingStatus status)
    {
        var usuarioId = Guid.NewGuid();

        var livro = new Book
        {
            UserId = usuarioId,
            Title = "Livro Teste",
            Author = "Autora Teste",
            PageCount = 100
        };

        return new Reading
        {
            UserId = usuarioId,
            BookId = livro.Id,
            Book = livro,
            Status = status,

            StartedAt = status == ReadingStatus.QueroLer
                ? null
                : new DateOnly(2026, 3, 10),

            FinishedAt = status == ReadingStatus.Lido
                ? new DateOnly(2026, 3, 20)
                : null
        };
    }
}


// Repositório simulado de leituras

internal sealed class ReadingRepositoryFake
    : IReadingRepository
{
    private readonly Reading? _leitura;

    public int TotalSalvamentos { get; private set; }

    public int QuantidadeConcluida { get; set; }

    public List<(Guid UsuarioId, int Ano)> Consultas
    { get; } = new();

    public ReadingRepositoryFake(Reading? leitura = null)
    {
        _leitura = leitura;
    }

    public Task<Reading?> GetByIdAndUserAsync(
        Guid readingId,
        Guid userId,
        CancellationToken ct = default)
    {
        return Task.FromResult(
            _leitura?.Id == readingId
            && _leitura?.UserId == userId
                ? _leitura
                : null);
    }

    public Task<int> CountCompletedByUserAndYearAsync(
        Guid userId,
        int year,
        CancellationToken ct = default)
    {
        Consultas.Add((userId, year));

        return Task.FromResult(QuantidadeConcluida);
    }

    public Task SaveChangesAsync(
        CancellationToken ct = default)
    {
        TotalSalvamentos++;

        return Task.CompletedTask;
    }

    public Task<List<Reading>> GetByUserAsync(
        Guid userId,
        ReadingStatus? status,
        int? year,
        CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<bool> ExistsBookInShelfAsync(
        Guid bookId,
        Guid userId,
        CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task AddAsync(
        Reading reading,
        CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task AddReviewAsync(
        Review review,
        CancellationToken ct = default)
        => throw new NotImplementedException();

    public void Delete(Reading reading)
        => throw new NotImplementedException();
}


// Repositório simulado de livros

internal sealed class BookRepositoryFake
    : IBookRepository
{
    public Task<List<Book>> GetAllByUserAsync(
        Guid userId,
        CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<Book?> GetByIdAndUserAsync(
        Guid bookId,
        Guid userId,
        CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<bool> IsInShelfAsync(
        Guid bookId,
        Guid userId,
        CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task AddAsync(
        Book book,
        CancellationToken ct = default)
        => throw new NotImplementedException();

    public void Delete(Book book)
        => throw new NotImplementedException();

    public Task SaveChangesAsync(
        CancellationToken ct = default)
        => throw new NotImplementedException();
}


// Relógio controlado para testes unitários

internal sealed class RelogioUnitario(int mes)
    : TimeProvider
{
    public override DateTimeOffset GetUtcNow()
    {
        return new DateTimeOffset(
            2026, mes, 1,
            12, 0, 0, TimeSpan.Zero);
    }
}