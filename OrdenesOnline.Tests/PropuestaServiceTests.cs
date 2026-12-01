using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Tests.TestDoubles;
using System.Net;
using System.Text.Json;

namespace OrdenesOnline.Tests;

public sealed class PropuestaServiceTests
{
    [Fact] public async Task DirectRepresentativeSubmissionWithoutGroupIsRejectedWithoutSavingOrCallingZapier()
    {
        var proposals=new FakePropuestaRepository();var config=MembershipConfiguration.Create();config.Miembros.Clear();
        var result=await CreateService(proposals,new FakeRepresentanteRepository(),HttpStatusCode.OK,membershipConfiguration:config).Create(7,CreateRequest());
        Assert.Equal(CreatePropuestaStatus.Forbidden,result.Status);Assert.Equal(CarteraPolicy.GrupoRequerido,result.Message);Assert.Equal(0,proposals.AddCalls);
    }
    [Theory]
    [InlineData("BVL")]
    [InlineData("Canaccord")]
    [InlineData("Euroclear")]
    public async Task Create_AfterClosing_DoesNotSaveOrNotify(string market)
    {
        var repository = new FakePropuestaRepository();
        var service = CreateService(repository, new FakeRepresentanteRepository(), HttpStatusCode.OK,
            "2026-09-07T20:00:00Z");
        var request = CreateRequest(); request.Mercado = market;
        var result = await service.Create(7, request);
        Assert.Equal(CreatePropuestaStatus.MarketClosed, result.Status);
        Assert.Equal(0, repository.AddCalls);
        Assert.Contains("08/09/2026", result.Message);
    }

    [Fact]
    public async Task Create_WhenZapierFails_KeepsProposalAndReportsPendingNotification()
    {
        var propuestaRepository = new FakePropuestaRepository();
        var representanteRepository = new FakeRepresentanteRepository();
        var service = CreateService(
            propuestaRepository,
            representanteRepository,
            HttpStatusCode.InternalServerError);

        var result = await service.Create(7, CreateRequest());

        Assert.Equal(CreatePropuestaStatus.Created, result.Status);
        Assert.Equal(123, result.PropuestaId);
        Assert.False(result.NotificationDelivered);
        Assert.Equal(1, propuestaRepository.AddCalls);
    }

    [Fact]
    public async Task Create_WhenZapierIsNotConfigured_KeepsProposalAndReportsPendingNotification()
    {
        var propuestaRepository = new FakePropuestaRepository();
        var representanteRepository = new FakeRepresentanteRepository();
        var service = CreateService(
            propuestaRepository,
            representanteRepository,
            HttpStatusCode.OK,
            zapierWebhookUrl: null);

        var result = await service.Create(7, CreateRequest());

        Assert.Equal(CreatePropuestaStatus.Created, result.Status);
        Assert.Equal(123, result.PropuestaId);
        Assert.False(result.NotificationDelivered);
        Assert.Equal(1, propuestaRepository.AddCalls);
    }

    [Fact]
    public async Task Create_DoesNotRestrictCosabcliForRepresentatives()
    {
        var propuestaRepository = new FakePropuestaRepository();
        var representanteRepository = new FakeRepresentanteRepository();
        var service = CreateService(
            propuestaRepository,
            representanteRepository,
            HttpStatusCode.OK);
        var request = CreateRequest();
        request.Cosabcli = "NO-AUTORIZADO";

        var result = await service.Create(7, request);

        Assert.Equal(CreatePropuestaStatus.Created, result.Status);
        Assert.Equal(1, propuestaRepository.AddCalls);
    }

    [Fact]
    public async Task CompraPorMontoDesdeRepresentantesNotificaElTopeConLaMonedaDelTicker()
    {
        var proposals = new FakePropuestaRepository();
        var webhook = new StubHttpMessageHandler(HttpStatusCode.OK);
        var service = CreateService(proposals, new FakeRepresentanteRepository(), HttpStatusCode.OK, webhook: webhook);
        var request = CreateRequest();
        request.Cantidad = 0;
        request.Monto = 4000m;

        var result = await service.Create(7, request);

        Assert.Equal(CreatePropuestaStatus.Created, result.Status);
        Assert.True(result.NotificationDelivered);
        Assert.Equal(4000m, proposals.SavedProposal!.Monto);
        using var payload = JsonDocument.Parse(webhook.Payload!);
        Assert.Equal(0, payload.RootElement.GetProperty("cantidad").GetInt32());
        Assert.Equal(4000m, payload.RootElement.GetProperty("montoMaximo").GetDecimal());
        Assert.Equal("PEN", payload.RootElement.GetProperty("moneda").GetString());
    }

    private static PropuestaService CreateService(
        IPropuestaRepository propuestaRepository,
        IRepresentanteRepository representanteRepository,
        HttpStatusCode zapierStatus,
        string utc = "2026-09-07T15:00:00Z",
        string? zapierWebhookUrl = "https://example.test/webhook",
        ConfiguracionRepresentantes? membershipConfiguration = null,
        StubHttpMessageHandler? webhook = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:ZapierWebhookUrl"] = zapierWebhookUrl
            })
            .Build();
        var httpClient = new HttpClient(webhook ?? new StubHttpMessageHandler(zapierStatus));
        var zapierService = new ZapierService(httpClient, configuration);

        return new PropuestaService(
            propuestaRepository,
            representanteRepository,
            zapierService,
            NullLogger<PropuestaService>.Instance,
            new MarketHoursService(configuration, new FixedTimeProvider(utc)),
            new RepresentantesConfiguracionTests.ConfigFake(membershipConfiguration??MembershipConfiguration.Create()),
            new ValorService(new FakeValorRepository("01")));
    }

    private static PropuestaCreateRequest CreateRequest() => new()
    {
        Cosabcli = "C001",
        Tipo = "Compra",
        TipoOrden = "Mercado",
        Cantidad = 10,
        Instrumento = "ABC",
        Mercado = "Local",
        Moneda = "PEN",
        Vigencia = "Día"
    };

    private sealed class FakePropuestaRepository : IPropuestaRepository
    {
        public int AddCalls { get; private set; }
        public Propuesta? SavedProposal { get; private set; }

        public Task AddAsync(Propuesta propuesta, CancellationToken cancellationToken = default)
        {
            AddCalls++;
            propuesta.PropuestaId = 123;
            SavedProposal = propuesta;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<IEnumerable<Propuesta>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IEnumerable<Propuesta>>([]);

        public Task<Propuesta?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult<Propuesta?>(null);

        public Task UpdateAsync(Propuesta propuesta, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class FakeRepresentanteRepository : IRepresentanteRepository
    {
        public Task<RepresentanteDTO?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult<RepresentanteDTO?>(new RepresentanteDTO
            {
                RepresentanteId = id,
                Nombre = "Representante",
                CorreoCorporativo = "representante@example.com",
                Dni = "12345678",
                Cosabcli = ["C001"]
            });

        public Task AddAsync(Representante representante, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IEnumerable<Representante>> GetAllAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Representante?> GetByEmail(string email, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PasswordValidationResult?> Login(
            string correoCorporativo,
            string password,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> UpdatePassword(
            string correoCorporativo,
            string password,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task UpdateAsync(Representante representante, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        public string? Payload { get; private set; }

        public StubHttpMessageHandler(HttpStatusCode statusCode)
        {
            _statusCode = statusCode;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Content is not null) Payload = await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(_statusCode);
        }
    }
}
