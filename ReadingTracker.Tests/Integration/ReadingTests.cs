using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ReadingTracker.Tests.Infrastructure;
using Xunit;

namespace ReadingTracker.Tests.Integration;

public class ReadingTests
{
    // EST-01 - Adicionar livro à estante

    [Fact]
    public async Task EST01_AdicionarLivroNaEstante()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var livroId = await CriarLivro(client);

        var response = await client.PostAsJsonAsync(
            "/api/readings", new { bookId = livroId });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var leitura = await LerJson(response);

        var id = leitura.GetProperty("id").GetGuid();

        Assert.NotEqual(Guid.Empty, id);

        Assert.Equal(livroId,
            leitura.GetProperty("bookId").GetGuid());

        ValidarLeitura(leitura, "QueroLer");

        var registrada = Assert.Single(await ListarEstante(client));

        Assert.Equal(id, registrada.GetProperty("id").GetGuid());
    }


    // EST-02 - Impedir livro duplicado

    [Fact]
    public async Task EST02_ImpedirLivroDuplicado()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var livroId = await CriarLivro(client);

        var leituraId = await AdicionarLeitura(client, livroId);

        var response = await client.PostAsJsonAsync(
            "/api/readings", new { bookId = livroId });

        await ValidarErro(
            response,
            HttpStatusCode.Conflict,
            "Este livro já está na sua estante.");

        var leitura = Assert.Single(await ListarEstante(client));

        Assert.Equal(leituraId,
            leitura.GetProperty("id").GetGuid());
    }


    // EST-03 - Livro inexistente ou de outra usuária

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EST03_ImpedirInclusaoIndevida(
        bool livroDeOutraUsuaria)
    {
        using var factory = new CustomWebApplicationFactory();

        using var clientA = await CriarClienteAutenticado(factory);
        using var clientB = await CriarClienteAutenticado(factory);

        var livroB = await CriarLivro(clientB);

        var livroId = livroDeOutraUsuaria
            ? livroB
            : Guid.NewGuid();

        var response = await clientA.PostAsJsonAsync(
            "/api/readings", new { bookId = livroId });

        await ValidarErro(
            response,
            HttpStatusCode.NotFound,
            "Livro não encontrado.");

        Assert.Empty(await ListarEstante(clientA));
        Assert.Empty(await ListarEstante(clientB));
    }


    // EST-04 - Consultar estante e isolamento

    [Fact]
    public async Task EST04_ConsultarEstante()
    {
        using var factory = new CustomWebApplicationFactory();

        using var clientA = await CriarClienteAutenticado(factory);
        using var clientB = await CriarClienteAutenticado(factory);

        Assert.Empty(await ListarEstante(clientA));

        var livroA = await CriarLivro(clientA);
        var livroB = await CriarLivro(clientB);

        var leituraA = await AdicionarLeitura(clientA, livroA);
        var leituraB = await AdicionarLeitura(clientB, livroB);

        var resultadoA = Assert.Single(await ListarEstante(clientA));
        var resultadoB = Assert.Single(await ListarEstante(clientB));

        Assert.Equal(leituraA,
            resultadoA.GetProperty("id").GetGuid());

        Assert.Equal(leituraB,
            resultadoB.GetProperty("id").GetGuid());

        Assert.Equal(livroA,
            resultadoA.GetProperty("bookId").GetGuid());

        Assert.Equal(livroB,
            resultadoB.GetProperty("bookId").GetGuid());

        Assert.Equal("Livro Teste",
            resultadoA.GetProperty("bookTitle").GetString());

        Assert.Equal("Autora Teste",
            resultadoA.GetProperty("bookAuthor").GetString());

        Assert.Equal(100,
            resultadoA.GetProperty("pageCount").GetInt32());

        ValidarLeitura(resultadoA, "QueroLer");
        ValidarLeitura(resultadoB, "QueroLer");
    }


    // EST-05 - Alterar status para Lendo

    [Fact]
    public async Task EST05_AlterarStatusParaLendo()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var id = await CriarLeitura(client);

        var response = await AlterarStatus(
            client, id, "Lendo", "2026-03-10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        ValidarLeitura(
            await LerJson(response),
            "Lendo", "2026-03-10");

        ValidarLeitura(
            await ConsultarLeitura(client, id),
            "Lendo", "2026-03-10");
    }


    // EST-06 - Data de início automática

    [Fact]
    public async Task EST06_PreencherDataInicioAutomaticamente()
    {
        using var factory = new CustomWebApplicationFactory();

        using var factoryComRelogio =
            factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureTestServices(services =>
                {
                    services.AddSingleton<TimeProvider>(
                        new RelogioFixo());
                });
            });

        using var client =
            await CriarClienteAutenticado(factoryComRelogio);

        var id = await CriarLeitura(client);

        var response = await AlterarStatus(
            client, id, "Lendo");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        ValidarLeitura(
            await LerJson(response),
            "Lendo", "2026-03-10");

        ValidarLeitura(
            await ConsultarLeitura(client, id),
            "Lendo", "2026-03-10");
    }


    // EST-07 - Concluir leitura com data válida

    [Theory]
    [InlineData("2026-03-10")]
    [InlineData("2026-03-20")]
    public async Task EST07_ConcluirLeituraComDataValida(
        string termino)
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var id = await CriarLeitura(client, "Lendo");

        var response = await AlterarStatus(
            client, id, "Lido", null, termino);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        ValidarLeitura(
            await LerJson(response),
            "Lido", "2026-03-10", termino);

        ValidarLeitura(
            await ConsultarLeitura(client, id),
            "Lido", "2026-03-10", termino);
    }


    // EST-08 - Impedir transições inválidas

    [Theory]
    [InlineData("QueroLer", "Lido")]
    [InlineData("Lendo", "QueroLer")]
    [InlineData("Lido", "Lendo")]
    public async Task EST08_ImpedirTransicoesInvalidas(
        string statusInicial, string statusDestino)
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var id = await CriarLeitura(client, statusInicial);

        var response = await AlterarStatus(
            client, id, statusDestino,
            "2026-03-10", "2026-03-20");

        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);

        await ValidarCampoErro(response, "Status");

        ValidarEstadoOriginal(
            await ConsultarLeitura(client, id),
            statusInicial);
    }


    // EST-09 - Concluir sem data de término

    [Fact]
    public async Task EST09_ImpedirConclusaoSemData()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var id = await CriarLeitura(client, "Lendo");

        var response = await AlterarStatus(
            client, id, "Lido");

        await ValidarErro(
            response,
            HttpStatusCode.BadRequest,
            "Ao marcar a leitura como 'Lido', a data de término é obrigatória.");

        await ValidarCampoErro(response, "FinishedAt");

        ValidarLeitura(
            await ConsultarLeitura(client, id),
            "Lendo", "2026-03-10");
    }


    // EST-10 - Término anterior ao início

    [Fact]
    public async Task EST10_ImpedirDataTerminoAnterior()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var id = await CriarLeitura(client, "Lendo");

        var response = await AlterarStatus(
            client, id, "Lido", null, "2026-03-05");

        await ValidarErro(
            response,
            HttpStatusCode.BadRequest,
            "A data de término não pode ser anterior à data de início.");

        await ValidarCampoErro(response, "FinishedAt");

        ValidarLeitura(
            await ConsultarLeitura(client, id),
            "Lendo", "2026-03-10");
    }


    // EST-11 - Status inexistente ou ausente

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EST11_RecusarStatusInvalido(
        bool statusAusente)
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var id = await CriarLeitura(client);

        var dados = new Dictionary<string, object>();

        if (!statusAusente)
        {
            dados["status"] = "Inexistente";
        }

        var response = await client.PatchAsJsonAsync(
            $"/api/readings/{id}/status", dados);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);

        ValidarLeitura(
            await ConsultarLeitura(client, id),
            "QueroLer");
    }


    // EST-12 - Alteração indevida de leitura

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EST12_ImpedirAlteracaoIndevida(
        bool leituraDeOutraUsuaria)
    {
        using var factory = new CustomWebApplicationFactory();

        using var clientA = await CriarClienteAutenticado(factory);
        using var clientB = await CriarClienteAutenticado(factory);

        var leituraB = await CriarLeitura(clientB);

        var id = leituraDeOutraUsuaria
            ? leituraB
            : Guid.NewGuid();

        var response = await AlterarStatus(
            clientA, id, "Lendo", "2026-03-10");

        await ValidarErro(
            response,
            HttpStatusCode.NotFound,
            "Leitura não encontrada na estante.");

        Assert.Empty(await ListarEstante(clientA));

        ValidarLeitura(
            await ConsultarLeitura(clientB, leituraB),
            "QueroLer");
    }


    // EST-13 - Filtrar por status

    [Theory]
    [InlineData("QueroLer")]
    [InlineData("Lendo")]
    [InlineData("Lido")]
    public async Task EST13_FiltrarPorStatus(string status)
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var queroLer = await CriarLeitura(client, "QueroLer");
        var lendo = await CriarLeitura(client, "Lendo");
        var lido = await CriarLeitura(client, "Lido");

        var esperado = status switch
        {
            "QueroLer" => queroLer,
            "Lendo" => lendo,
            _ => lido
        };

        var resultado = Assert.Single(
            await ListarEstante(client, $"?status={status}"));

        Assert.Equal(status,
            resultado.GetProperty("status").GetString());

        Assert.Equal(esperado,
            resultado.GetProperty("id").GetGuid());
    }


    // EST-14 - Filtrar por ano de conclusão

    [Fact]
    public async Task EST14_FiltrarPorAno()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var leitura2026 = await CriarLeitura(
            client, "Lido", "2025-12-20", "2026-01-10");

        await CriarLeitura(
            client, "Lido", "2025-03-10", "2025-03-20");

        await CriarLeitura(client, "Lendo");

        var resultado = Assert.Single(
            await ListarEstante(client, "?year=2026"));

        Assert.Equal(leitura2026,
            resultado.GetProperty("id").GetGuid());

        ValidarLeitura(
            resultado,
            "Lido", "2025-12-20", "2026-01-10");
    }


    // EST-15 - Combinação de filtros

    [Fact]
    public async Task EST15_CombinarFiltros()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var id2026 = await CriarLeitura(client, "Lido");

        await CriarLeitura(
            client, "Lido", "2025-03-10", "2025-03-20");

        await CriarLeitura(client, "Lendo");

        var resultado = Assert.Single(
            await ListarEstante(
                client, "?status=Lido&year=2026"));

        Assert.Equal(id2026,
            resultado.GetProperty("id").GetGuid());

        Assert.Equal("Lido",
            resultado.GetProperty("status").GetString());

        Assert.Empty(await ListarEstante(
            client, "?status=Lendo&year=2026"));
    }


    // EST-16 - Registrar releitura

    [Fact]
    public async Task EST16_RegistrarReleitura()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var livro = await CriarLivro(client);

        var leituraOriginal =
            await AdicionarLeitura(client, livro);

        await AvancarLeitura(
            client, leituraOriginal, "Lido");

        var response = await client.PostAsync(
            $"/api/readings/reread/{livro}", null);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var releitura = await LerJson(response);

        var novoId = releitura.GetProperty("id").GetGuid();

        Assert.NotEqual(Guid.Empty, novoId);
        Assert.NotEqual(leituraOriginal, novoId);

        Assert.Equal(livro,
            releitura.GetProperty("bookId").GetGuid());

        ValidarLeitura(releitura, "QueroLer");

        var estante = await ListarEstante(client);

        var livroNaEstante = Assert.Single(estante);

        Assert.Equal(livro,
            livroNaEstante.GetProperty("bookId").GetGuid());

        Assert.Equal(novoId,
            livroNaEstante.GetProperty("id").GetGuid());

        ValidarLeitura(livroNaEstante, "QueroLer");

        var historico = Assert.Single(
            livroNaEstante.GetProperty("history")
                .EnumerateArray().ToArray());

        Assert.Equal(leituraOriginal,
            historico.GetProperty("id").GetGuid());

        ValidarLeitura(
            historico,
            "Lido", "2026-03-10", "2026-03-20");
    }


    // EST-17 - Releitura sem inclusão anterior

    [Fact]
    public async Task EST17_ImpedirReleituraSemHistorico()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var livro = await CriarLivro(client);

        var response = await client.PostAsync(
            $"/api/readings/reread/{livro}", null);

        await ValidarErro(
            response,
            HttpStatusCode.BadRequest,
            "Adicione o livro à estante antes de registrar uma releitura.");

        Assert.Empty(await ListarEstante(client));
    }


    // EST-18 - Releitura com leitura ativa

    [Theory]
    [InlineData("QueroLer")]
    [InlineData("Lendo")]
    public async Task EST18_ImpedirReleituraAtiva(
        string status)
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var livro = await CriarLivro(client);

        var id = await AdicionarLeitura(client, livro);

        await AvancarLeitura(client, id, status);

        var response = await client.PostAsync(
            $"/api/readings/reread/{livro}", null);

        await ValidarErro(
            response,
            HttpStatusCode.Conflict,
            "Já existe uma leitura em andamento ou planejada para este livro.");

        var leitura = Assert.Single(await ListarEstante(client));

        Assert.Equal(id, leitura.GetProperty("id").GetGuid());

        ValidarEstadoOriginal(leitura, status);
    }


    // EST-19 - Releitura indevida

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EST19_ImpedirReleituraIndevida(
        bool livroDeOutraUsuaria)
    {
        using var factory = new CustomWebApplicationFactory();

        using var clientA = await CriarClienteAutenticado(factory);
        using var clientB = await CriarClienteAutenticado(factory);

        var livroB = await CriarLivro(clientB);

        var leituraB = await AdicionarLeitura(clientB, livroB);

        await AvancarLeitura(clientB, leituraB, "Lido");

        var livro = livroDeOutraUsuaria
            ? livroB
            : Guid.NewGuid();

        var response = await clientA.PostAsync(
            $"/api/readings/reread/{livro}", null);

        await ValidarErro(
            response,
            HttpStatusCode.NotFound,
            "Livro não encontrado.");

        Assert.Empty(await ListarEstante(clientA));

        var leitura = Assert.Single(await ListarEstante(clientB));

        Assert.Equal(leituraB,
            leitura.GetProperty("id").GetGuid());

        ValidarEstadoOriginal(leitura, "Lido");
    }


    // EST-20 - Remover leitura

    [Fact]
    public async Task EST20_RemoverLeitura()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var id = await CriarLeitura(client);

        var response = await client.DeleteAsync(
            $"/api/readings/{id}");

        Assert.Equal(
            HttpStatusCode.NoContent,
            response.StatusCode);

        Assert.Empty(await ListarEstante(client));
    }


    // EST-21 - Impedir remoção indevida

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EST21_ImpedirRemocaoIndevida(
        bool leituraDeOutraUsuaria)
    {
        using var factory = new CustomWebApplicationFactory();

        using var clientA = await CriarClienteAutenticado(factory);
        using var clientB = await CriarClienteAutenticado(factory);

        var leituraB = await CriarLeitura(clientB);

        var id = leituraDeOutraUsuaria
            ? leituraB
            : Guid.NewGuid();

        var response = await clientA.DeleteAsync(
            $"/api/readings/{id}");

        await ValidarErro(
            response,
            HttpStatusCode.NotFound,
            "Leitura não encontrada na estante.");

        Assert.Empty(await ListarEstante(clientA));

        var leitura = Assert.Single(await ListarEstante(clientB));

        Assert.Equal(leituraB,
            leitura.GetProperty("id").GetGuid());

        ValidarLeitura(leitura, "QueroLer");
    }


    // EST-22 - Alteração da data de início ao concluir leitura

    [Theory]
    [InlineData("2026-03-15", "2026-03-20")]
    [InlineData("2026-03-01", "2026-03-05")]
    [InlineData("2026-03-20", "2026-03-20")]
    public async Task EST22_PermitirAlteracaoDataInicio(
        string novoInicio, string termino)
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var id = await CriarLeitura(client, "Lendo");

        var response = await AlterarStatus(
            client, id, "Lido", novoInicio, termino);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        ValidarLeitura(
            await LerJson(response),
            "Lido", novoInicio, termino);

        ValidarLeitura(
            await ConsultarLeitura(client, id),
            "Lido", novoInicio, termino);
    }


    // EST-23 - Impedir alteração com datas inválidas

    [Theory]
    [InlineData("2026-03-25", "2026-03-20")]
    [InlineData("2026-03-15", null)]
    public async Task EST23_ImpedirAlteracaoComDatasInvalidas(
        string novoInicio, string? termino)
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var id = await CriarLeitura(client, "Lendo");

        var response = await AlterarStatus(
            client, id, "Lido", novoInicio, termino);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);

        await ValidarCampoErro(response, "FinishedAt");

        ValidarLeitura(
            await ConsultarLeitura(client, id),
            "Lendo", "2026-03-10");
    }


    // EST-24 - Validar filtros após releitura

    [Fact]
    public async Task EST24_FiltrarEstanteAposReleitura()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var livro = await CriarLivro(client);

        var leituraOriginal =
            await AdicionarLeitura(client, livro);

        await AvancarLeitura(
            client, leituraOriginal, "Lido",
            "2026-03-10", "2026-03-20");

        var response = await client.PostAsync(
            $"/api/readings/reread/{livro}", null);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var releitura = await LerJson(response);
        var novoId = releitura.GetProperty("id").GetGuid();

        // Filtrar por QueroLer
        var queroLer = Assert.Single(
            await ListarEstante(client, "?status=QueroLer"));

        Assert.Equal(novoId,
            queroLer.GetProperty("id").GetGuid());

        ValidarLeitura(queroLer, "QueroLer");

        // Filtrar por Lido
        var lido = Assert.Single(
            await ListarEstante(client, "?status=Lido"));

        Assert.Equal(leituraOriginal,
            lido.GetProperty("id").GetGuid());

        ValidarLeitura(
            lido, "Lido", "2026-03-10", "2026-03-20");

        // Filtrar pelo ano de conclusão
        var leitura2026 = Assert.Single(
            await ListarEstante(client, "?year=2026"));

        Assert.Equal(leituraOriginal,
            leitura2026.GetProperty("id").GetGuid());

        // Filtros sem resultados
        Assert.Empty(await ListarEstante(
            client, "?year=2025"));

        Assert.Empty(await ListarEstante(
            client, "?status=Lendo"));
    }


    // EST-25 - Preservar histórico e avaliações

    [Fact]
    public async Task EST25_PreservarHistoricoEAvaliacoes()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var livro = await CriarLivro(client);

        // Primeira leitura
        var primeiraLeitura =
            await AdicionarLeitura(client, livro);

        await AvancarLeitura(
            client, primeiraLeitura, "Lido",
            "2026-03-10", "2026-03-20");

        var primeiraAvaliacao = await client.PutAsJsonAsync(
            $"/api/readings/{primeiraLeitura}/review",
            new
            {
                rating = 4,
                comment = "Primeira leitura"
            });

        Assert.True(primeiraAvaliacao.IsSuccessStatusCode);

        // Segunda leitura
        var response = await client.PostAsync(
            $"/api/readings/reread/{livro}", null);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var segundaLeitura = (await LerJson(response))
            .GetProperty("id").GetGuid();

        await AvancarLeitura(
            client, segundaLeitura, "Lido",
            "2026-04-10", "2026-04-20");

        var segundaAvaliacao = await client.PutAsJsonAsync(
            $"/api/readings/{segundaLeitura}/review",
            new
            {
                rating = 5,
                comment = "Segunda leitura"
            });

        Assert.True(segundaAvaliacao.IsSuccessStatusCode);

        // Terceira leitura
        var terceiraResponse = await client.PostAsync(
            $"/api/readings/reread/{livro}", null);

        Assert.Equal(
            HttpStatusCode.Created,
            terceiraResponse.StatusCode);

        var terceiraLeitura = (await LerJson(terceiraResponse))
            .GetProperty("id").GetGuid();

        // Validar livro único na estante
        var estante = Assert.Single(
            await ListarEstante(client));

        Assert.Equal(livro,
            estante.GetProperty("bookId").GetGuid());

        Assert.Equal(terceiraLeitura,
            estante.GetProperty("id").GetGuid());

        ValidarLeitura(estante, "QueroLer");

        Assert.Equal(
            JsonValueKind.Null,
            estante.GetProperty("review").ValueKind);

        // Validar histórico
        var historico = estante.GetProperty("history")
            .EnumerateArray().ToArray();

        Assert.Equal(2, historico.Length);

        var primeira = Assert.Single(
            historico,
            h => h.GetProperty("id").GetGuid() == primeiraLeitura);

        var segunda = Assert.Single(
            historico,
            h => h.GetProperty("id").GetGuid() == segundaLeitura);

        ValidarLeitura(
            primeira, "Lido", "2026-03-10", "2026-03-20");

        ValidarLeitura(
            segunda, "Lido", "2026-04-10", "2026-04-20");

        // Validar avaliações anteriores
        var avaliacao1 = primeira.GetProperty("review");
        var avaliacao2 = segunda.GetProperty("review");

        Assert.Equal(4,
            avaliacao1.GetProperty("rating").GetInt32());

        Assert.Equal("Primeira leitura",
            avaliacao1.GetProperty("comment").GetString());

        Assert.Equal(5,
            avaliacao2.GetProperty("rating").GetInt32());

        Assert.Equal("Segunda leitura",
            avaliacao2.GetProperty("comment").GetString());
    }


    // EST-26 - Impedir duplicidade em requisições simultâneas

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EST26_ImpedirDuplicidadeSimultanea(
        bool releitura)
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = await CriarClienteAutenticado(factory);

        var livro = await CriarLivro(client);

        if (releitura)
        {
            var leituraOriginal =
                await AdicionarLeitura(client, livro);

            await AvancarLeitura(
                client, leituraOriginal, "Lido");
        }

        // Enviar duas requisições concorrentes
        var respostas = releitura
            ? await Task.WhenAll(
                client.PostAsync(
                    $"/api/readings/reread/{livro}", null),
                client.PostAsync(
                    $"/api/readings/reread/{livro}", null))
            : await Task.WhenAll(
                client.PostAsJsonAsync(
                    "/api/readings", new { bookId = livro }),
                client.PostAsJsonAsync(
                    "/api/readings", new { bookId = livro }));

        // Somente uma requisição deve ser aceita
        Assert.Single(
            respostas,
            r => r.StatusCode == HttpStatusCode.Created);

        Assert.Single(
            respostas,
            r => r.StatusCode == HttpStatusCode.Conflict);

        // Validar livro único na estante
        var estante = Assert.Single(
            await ListarEstante(client));

        Assert.Equal(
            livro,
            estante.GetProperty("bookId").GetGuid());

        ValidarLeitura(estante, "QueroLer");

        // Garantir que não existem duplicidades no histórico
        var historico = estante.GetProperty("history")
            .EnumerateArray().ToArray();

        Assert.Equal(
            releitura ? 1 : 0,
            historico.Length);

        if (releitura)
        {
            ValidarLeitura(
                Assert.Single(historico),
                "Lido", "2026-03-10", "2026-03-20");
        }
    }


    // METODOS AUXILIARES

    private static async Task<HttpClient>
        CriarClienteAutenticado(
            WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false
            });

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new
            {
                name = "Usuária Teste",
                email = $"teste-{Guid.NewGuid()}@example.com",
                password = "Teste123"
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var json = await LerJson(response);

        var token = json.GetProperty("token").GetString();

        Assert.False(string.IsNullOrWhiteSpace(token));

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        return client;
    }


    private static async Task<Guid> CriarLivro(
        HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/books",
            new
            {
                title = "Livro Teste",
                author = "Autora Teste",
                pageCount = 100
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var json = await LerJson(response);

        var id = json.GetProperty("id").GetGuid();

        Assert.NotEqual(Guid.Empty, id);

        return id;
    }


    private static async Task<Guid> AdicionarLeitura(
        HttpClient client, Guid livroId)
    {
        var response = await client.PostAsJsonAsync(
            "/api/readings",
            new { bookId = livroId });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var json = await LerJson(response);

        var id = json.GetProperty("id").GetGuid();

        Assert.NotEqual(Guid.Empty, id);

        return id;
    }


    private static async Task<Guid> CriarLeitura(
        HttpClient client,
        string status = "QueroLer",
        string inicio = "2026-03-10",
        string termino = "2026-03-20")
    {
        var livro = await CriarLivro(client);

        var leitura = await AdicionarLeitura(client, livro);

        await AvancarLeitura(
            client, leitura, status, inicio, termino);

        return leitura;
    }


    private static async Task AvancarLeitura(
        HttpClient client,
        Guid id,
        string status,
        string inicio = "2026-03-10",
        string termino = "2026-03-20")
    {
        if (status == "Lendo" || status == "Lido")
        {
            var response = await AlterarStatus(
                client, id, "Lendo", inicio);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        if (status == "Lido")
        {
            var response = await AlterarStatus(
                client, id, "Lido", null, termino);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }


    private static Task<HttpResponseMessage> AlterarStatus(
        HttpClient client,
        Guid id,
        string status,
        string? inicio = null,
        string? termino = null)
    {
        return client.PatchAsJsonAsync(
            $"/api/readings/{id}/status",
            new
            {
                status,
                startedAt = inicio,
                finishedAt = termino
            });
    }


    private static async Task<JsonElement[]> ListarEstante(
        HttpClient client,
        string filtro = "")
    {
        var response = await client.GetAsync(
            "/api/readings" + filtro);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await LerJson(response);

        return json.EnumerateArray().ToArray();
    }


    private static async Task<JsonElement> ConsultarLeitura(
        HttpClient client, Guid id)
    {
        var estante = await ListarEstante(client);

        return Assert.Single(
            estante,
            l => l.GetProperty("id").GetGuid() == id);
    }


    private static async Task<JsonElement> LerJson(
        HttpResponseMessage response)
    {
        using var documento = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        return documento.RootElement.Clone();
    }


    private static void ValidarLeitura(
        JsonElement leitura,
        string status,
        string? inicio = null,
        string? termino = null)
    {
        Assert.Equal(
            status,
            leitura.GetProperty("status").GetString());

        Assert.Equal(
            inicio,
            leitura.GetProperty("startedAt").GetString());

        Assert.Equal(
            termino,
            leitura.GetProperty("finishedAt").GetString());
    }


    private static void ValidarEstadoOriginal(
        JsonElement leitura, string status)
    {
        var inicio = status == "QueroLer"
            ? null : "2026-03-10";

        var termino = status == "Lido"
            ? "2026-03-20" : null;

        ValidarLeitura(leitura, status, inicio, termino);
    }


    private static async Task ValidarErro(
        HttpResponseMessage response,
        HttpStatusCode status,
        string mensagem)
    {
        Assert.Equal(status, response.StatusCode);

        var json = await LerJson(response);

        Assert.Equal(
            (int)status,
            json.GetProperty("status").GetInt32());

        Assert.Equal(
            mensagem,
            json.GetProperty("title").GetString());
    }


    private static async Task ValidarCampoErro(
        HttpResponseMessage response,
        string campo)
    {
        var json = await LerJson(response);

        var erro = Assert.Single(
            json.GetProperty("errors").EnumerateObject(),
            e => e.Name.Equals(
                campo,
                StringComparison.OrdinalIgnoreCase));

        Assert.True(erro.Value.GetArrayLength() > 0);
    }


    // Relógio controlado para o teste EST-06

    private sealed class RelogioFixo : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(
                2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
        }
    }
}
