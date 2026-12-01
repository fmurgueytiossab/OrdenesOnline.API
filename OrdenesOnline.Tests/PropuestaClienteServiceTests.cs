using Microsoft.Extensions.Configuration;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Tests.TestDoubles;

namespace OrdenesOnline.Tests;

public sealed class PropuestaClienteServiceTests
{
    [Fact] public async Task DirectClientSubmissionWithoutGroupIsRejectedBeforeSaveOrSignatureSending()
    {
        var proposals=new FakePropuestaRepository();var signing=new FakeDocuSignService();
        var config=MembershipConfiguration.Create();config.Miembros.Clear();
        var result=await CreateService(proposals,signing,membershipConfiguration:config).Create(7,CreateRequest("BVL"));
        Assert.Equal(CreatePropuestaClienteStatus.CosabcliForbidden,result.Status);Assert.Equal(CarteraPolicy.GrupoRequerido,result.Advertencia);
        Assert.Equal(0,proposals.AddCalls);Assert.Equal(0,signing.PrepareCalls);Assert.Equal(0,signing.SendCalls);
    }
    [Fact]
    public async Task RetryReturnsOriginalProposalWithoutPreparingOrSendingAgain()
    {
        var proposals = new FakePropuestaRepository(); var signing = new FakeDocuSignService();
        var service = CreateService(proposals, signing); var id = Guid.NewGuid();
        var first = CreateRequest("BVL"); first.SolicitudId = id;
        var created = await service.Create(7, first);
        proposals.EnvioConfirmado = true;
        var retry = CreateRequest("01"); retry.SolicitudId = id; retry.RevisionResponsables = "otra-revision";
        var replay = await service.Create(7, retry);
        Assert.Equal(created.PropuestaId, replay.PropuestaId); Assert.True(replay.Reutilizada); Assert.True(replay.DocuSignEnviado);
        Assert.Equal(1, proposals.AddCalls); Assert.Equal(1, signing.SendCalls); Assert.Equal(1, signing.PrepareCalls);
    }

    [Fact]
    public async Task RetryAfterFailureFollowingInsertDoesNotCreateOrSendAnotherProposal()
    {
        var proposals = new FakePropuestaRepository();
        var signing = new FakeDocuSignService(() => throw new IOException("Respuesta perdida despues del registro."));
        var service = CreateService(proposals, signing); var id = Guid.NewGuid();
        var first = CreateRequest("BVL"); first.SolicitudId = id;
        await Assert.ThrowsAsync<IOException>(() => service.Create(7, first));
        var retry = CreateRequest("BVL"); retry.SolicitudId = id;
        var result = await service.Create(7, retry);
        Assert.Equal(123, result.PropuestaId); Assert.True(result.Reutilizada); Assert.False(result.DocuSignEnviado);
        Assert.NotNull(result.Advertencia); Assert.Equal(1, proposals.AddCalls); Assert.Equal(1, signing.PrepareCalls);
    }

    [Fact]
    public async Task ConcurrentInsertCollisionReturnsTheWinnerWithoutSendingAgain()
    {
        var proposals = new FakePropuestaRepository(); var signing = new FakeDocuSignService();
        var service = CreateService(proposals, signing); var id = Guid.NewGuid();
        var first = CreateRequest("BVL"); first.SolicitudId = id; await service.Create(7, first);
        proposals.SkipNextLookup = true;
        var retry = CreateRequest("BVL"); retry.SolicitudId = id;
        var result = await service.Create(7, retry);
        Assert.True(result.Reutilizada); Assert.Equal(1, proposals.AddCalls); Assert.Equal(1, signing.SendCalls);
    }

    [Fact]
    public async Task ReusingRequestWithDifferentOrderRejectsItAndDistinctRequestCanCreateAnEqualOrder()
    {
        var proposals = new FakePropuestaRepository(); var signing = new FakeDocuSignService();
        var service = CreateService(proposals, signing); var id = Guid.NewGuid();
        var first = CreateRequest("BVL"); first.SolicitudId = id; await service.Create(7, first);
        var changed = CreateRequest("BVL"); changed.SolicitudId = id; changed.Cantidad = 11;
        Assert.Equal(CreatePropuestaClienteStatus.SolicitudConflict, (await service.Create(7, changed)).Status);
        Assert.Equal(1, proposals.AddCalls); Assert.Equal(1, signing.SendCalls);
        var intentionalNew = CreateRequest("BVL"); intentionalNew.SolicitudId = Guid.NewGuid();
        Assert.False((await service.Create(7, intentionalNew)).Reutilizada);
        Assert.Equal(2, proposals.AddCalls); Assert.Equal(2, signing.SendCalls);
    }
    [Fact]
    public async Task SelectedFormalResponsibleReachesDocuSignWithoutChangingCreatorOrState()
    {
        var proposals=new FakePropuestaRepository();var signing=new FakeDocuSignService();
        var config=RepresentantesConfiguracionTests.Configuration();

        var settings=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"Representantes:UsarGestoresExplicitos","true"}}).Build();
        var responsibilities=new RepresentantesConfiguracionService(new RepresentantesConfiguracionTests.ConfigFake(config),
            new RepresentantesConfiguracionTests.OpersabFake(),proposals,settings,TimeProvider.System);
        var choices=await responsibilities.GetAsync(4,"C001","ABC",default);
        var request=CreateRequest("BVL");request.TitularRepresentanteId=3;request.ResponsableOrdenRepresentanteId=2;
        request.ResponsableOperacionRepresentanteId=5;request.ModalidadReferencia="Manual";request.RevisionResponsables=choices.Revision;
        var result=await CreateService(proposals,signing,responsables:responsibilities).Create(4,request);
        Assert.Equal(CreatePropuestaClienteStatus.Created,result.Status);Assert.Equal(1,proposals.AddCalls);Assert.Equal(1,signing.SendCalls);
        Assert.Equal(4,proposals.SavedProposal!.CreadoPorRepresentanteId);Assert.Equal(3,proposals.SavedProposal.TitularRepresentanteId);
        Assert.Equal("Persona 2",signing.FormalResponsible);Assert.Equal(5,proposals.SavedProposal.ResponsableOperacionRepresentanteId);
        Assert.Equal("Pendiente",proposals.SavedProposal.Estado);
    }
    [Fact]
    public async Task LegacyReviewToken_CannotAcceptDocuSignProposal()
    {
        var proposals = new FakePropuestaRepository();
        await proposals.AddAsync(new Propuesta());
        var tokens = new FakeActionTokenRepository();
        var tokenService = CreateActionTokenService(tokens);
        var token = await tokenService.CreateProposalReviewTokenAsync(7, 123);
        var service = CreateService(proposals, new FakeDocuSignService(), tokens,
            docuSignRepository: new FakeDocuSignRepository { HasEnvelope = true });
        Assert.Equal(PropuestaClienteReviewStatus.InvalidToken, (await service.GetReview(token.Value)).Status);
        Assert.Equal(PropuestaClienteDecisionStatus.InvalidToken, (await service.Decide(token.Value, "Aceptado")).Status);
        Assert.Equal("Pendiente", proposals.SavedProposal?.Estado);
        Assert.NotNull(await tokenService.ValidateAsync(token.Value, ActionTokenService.ProposalReviewType));
    }

    [Theory]
    [InlineData("BVL")]
    [InlineData("Canaccord")]
    [InlineData("Euroclear")]
    public async Task Create_AfterClosing_PersistsAndSendsNextSessionDate(string market)
    {
        var repository = new FakePropuestaRepository();
        var email = new FakeDocuSignService();
        var service = CreateService(repository, email, utc: "2026-09-07T20:00:00Z");
        var request = CreateRequest(market); request.Vigencia = "Solo el 08/09/2026";
        var result = await service.Create(7, request);
        Assert.Equal(CreatePropuestaClienteStatus.Created, result.Status);
        Assert.Equal("Solo el 08/09/2026", repository.SavedProposal?.Vigencia);
        Assert.Contains("Solo el 08/09/2026", email.Body);
    }

    [Fact]
    public async Task Create_StaleTodayAfterClosing_DoesNotSaveOrSend()
    {
        var repository = new FakePropuestaRepository();
        var email = new FakeDocuSignService();
        var service = CreateService(repository, email, utc: "2026-09-07T20:00:00Z");
        var request = CreateRequest("BVL"); request.Vigencia = "Por hoy : 07/09/2026";
        var result = await service.Create(7, request);
        Assert.Equal(CreatePropuestaClienteStatus.InvalidValidity, result.Status);
        Assert.Equal(0, repository.AddCalls);
        Assert.Equal(0, email.SendCalls);
    }

    [Fact]
    public async Task Create_SavesProposalBeforeSendingForSignature()
    {
        var propuestaRepository = new FakePropuestaRepository();
        var emailService = new FakeDocuSignService(() => Assert.Equal(1, propuestaRepository.AddCalls));
        var service = CreateService(propuestaRepository, emailService);

        var result = await service.Create(7, CreateRequest("canaccord renta4"));

        Assert.Equal(CreatePropuestaClienteStatus.Created, result.Status);
        Assert.Equal(123, result.PropuestaId);
        Assert.True(result.DocuSignEnviado);
        Assert.False(result.EmailDelivered);
        Assert.NotNull(result.EnvelopeId);
        Assert.Contains("Canaccord", emailService.Body);
        Assert.Contains("Compra", emailService.Body);
        Assert.Contains("ABC", emailService.Body);
        Assert.DoesNotContain("revision?token=", emailService.Body);
        Assert.Equal("Canaccord", propuestaRepository.SavedProposal?.Mercado);
        Assert.Equal("Pendiente", propuestaRepository.SavedProposal?.Estado);
    }

    [Fact]
    public async Task Create_WhenDocuSignFails_KeepsProposalAndReportsPendingSignature()
    {
        var propuestaRepository = new FakePropuestaRepository();
        var emailService = new FakeDocuSignService(throwOnSend: true);
        var service = CreateService(propuestaRepository, emailService);

        var result = await service.Create(7, CreateRequest("Euroclear"));

        Assert.Equal(CreatePropuestaClienteStatus.Created, result.Status);
        Assert.Equal(123, result.PropuestaId);
        Assert.False(result.DocuSignEnviado);
        Assert.Equal(1, propuestaRepository.AddCalls);
    }

    [Fact]
    public async Task Create_WhenCosabcliIsNotAuthorized_DoesNotSaveOrSend()
    {
        var propuestaRepository = new FakePropuestaRepository();
        var emailService = new FakeDocuSignService();
        var service = CreateService(propuestaRepository, emailService);
        var request = CreateRequest("BVL");
        request.Cosabcli = "NO-AUTORIZADO";

        var result = await service.Create(7, request);

        Assert.Equal(CreatePropuestaClienteStatus.CosabcliForbidden, result.Status);
        Assert.Equal(0, propuestaRepository.AddCalls);
        Assert.Equal(0, emailService.SendCalls);
    }

    [Fact]
    public async Task Create_WhenClientBelongsToResolvedManager_SavesProposal()
    {
        var propuestaRepository = new FakePropuestaRepository();
        var emailService = new FakeDocuSignService();
        var clientScopeRepository = new FakeRepresentanteClientScopeRepository(
            clientCodes: ["C001", "C002"]);
        var service = CreateService(
            propuestaRepository,
            emailService,
            clientScopeRepository: clientScopeRepository);
        var request = CreateRequest("BVL");
        request.Cosabcli = "C002";

        var result = await service.Create(7, request);

        Assert.Equal(CreatePropuestaClienteStatus.Created, result.Status);
        Assert.Equal("C002", propuestaRepository.SavedProposal?.Cosabcli);
    }

    [Fact]
    public async Task Create_WhenMarketIsNotSupported_DoesNotSaveOrSend()
    {
        var propuestaRepository = new FakePropuestaRepository();
        var emailService = new FakeDocuSignService();
        var service = CreateService(propuestaRepository, emailService);

        var result = await service.Create(7, CreateRequest("Extranjero"));

        Assert.Equal(CreatePropuestaClienteStatus.InvalidMarket, result.Status);
        Assert.Equal(0, propuestaRepository.AddCalls);
        Assert.Equal(0, emailService.SendCalls);
    }

    [Fact]
    public async Task Decide_WithReviewToken_AcceptsProposalAndConsumesToken()
    {
        var propuestaRepository = new FakePropuestaRepository();
        await propuestaRepository.AddAsync(new Propuesta
        {
            NombreOperador = "Representante",
            CorreoCorporativo = "representante@example.com",
            Cosabcli = "C001",
            Tipo = "Compra",
            TipoOrden = "Mercado",
            Cantidad = 10,
            Instrumento = "ABC",
            Mercado = "BVL",
            Vigencia = "Día"
        });
        var tokenRepository = new FakeActionTokenRepository();
        var service = CreateService(
            propuestaRepository,
            new FakeDocuSignService(),
            tokenRepository);
        var actionTokenService = CreateActionTokenService(tokenRepository);
        var issued = await actionTokenService.CreateProposalReviewTokenAsync(7, 123);

        var review = await service.GetReview(issued.Value);
        var decision = await service.Decide(issued.Value, "aceptado");

        Assert.Equal(PropuestaClienteReviewStatus.Valid, review.Status);
        Assert.Equal(PropuestaClienteDecisionStatus.Updated, decision.Status);
        Assert.Equal("Aceptado", decision.Estado);
        Assert.Null(await actionTokenService.ValidateAsync(
            issued.Value,
            ActionTokenService.ProposalReviewType));
    }

    private static PropuestaClienteService CreateService(
        IPropuestaRepository propuestaRepository,
        IDocuSignPropuestas emailService,
        FakeActionTokenRepository? tokenRepository = null,
        IRepresentanteClientScopeRepository? clientScopeRepository = null,
        string utc = "2026-09-07T15:00:00Z",
        FakeDocuSignRepository? docuSignRepository = null,
        IPropuestaResponsablesService? responsables = null,
        ConfiguracionRepresentantes? membershipConfiguration = null,
        IValorRepository? valores = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:ClientesFrontendUrl"] = "http://localhost:4200",
                ["ActionTokens:ProposalReviewMinutes"] = "1440"
            })
            .Build();
        var actionTokenService = new ActionTokenService(
            tokenRepository ?? new FakeActionTokenRepository(),
            configuration);

        return new PropuestaClienteService(
            propuestaRepository,
            new FakeRepresentanteRepository(),
            clientScopeRepository ?? new FakeRepresentanteClientScopeRepository(),
            emailService,
            docuSignRepository ?? new FakeDocuSignRepository(),
            actionTokenService,
            new MarketHoursService(configuration, new FixedTimeProvider(utc)),
            new RepresentantesConfiguracionTests.ConfigFake(membershipConfiguration??MembershipConfiguration.Create()),
            new ValorService(valores ?? new FakeValorRepository("01")), responsables,
            propuestaRepository as IPropuestaSolicitudRepository);
    }

    [Fact]
    public async Task CompraPorMontoValidaLaMonedaDelTickerYGuardaElTopeSinFijarCantidad()
    {
        var proposals = new FakePropuestaRepository();
        var signing = new FakeDocuSignService();
        var service = CreateService(proposals, signing, valores: new FakeValorRepository("02"));
        var request = CreateRequest("BVL");
        request.Cantidad = 0;
        request.Precio = null;
        request.TipoOrden = "Mercado";
        request.Monto = 4000.25m;
        request.Moneda = "dólares";

        var result = await service.Create(7, request);

        Assert.Equal(CreatePropuestaClienteStatus.Created, result.Status);
        Assert.Equal(0, proposals.SavedProposal!.Cantidad);
        Assert.Equal(4000.25m, proposals.SavedProposal.Monto);
        Assert.Equal(1, signing.SendCalls);
    }

    [Theory]
    [InlineData("USD", 4000.0)]
    [InlineData("PEN", 4000.001)]
    [InlineData("PEN", 0.0)]
    public async Task RechazaPresupuestoEnOtraMonedaOConMontoInvalidoAntesDeGuardar(string moneda, double monto)
    {
        var proposals = new FakePropuestaRepository();
        var signing = new FakeDocuSignService();
        var service = CreateService(proposals, signing);
        var request = CreateRequest("BVL");
        request.Cantidad = 0;
        request.Monto = (decimal)monto;
        request.Moneda = moneda;

        var error = await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.Create(7, request));

        Assert.Equal(400, error.StatusCode);
        Assert.Equal(0, proposals.AddCalls);
        Assert.Equal(0, signing.PrepareCalls);
    }

    private static ActionTokenService CreateActionTokenService(
        FakeActionTokenRepository repository)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ActionTokens:ProposalReviewMinutes"] = "1440"
            })
            .Build();

        return new ActionTokenService(repository, configuration);
    }

    private static PropuestaClienteCreateRequest CreateRequest(string market) => new()
    {
        CorreoCliente = "cliente@example.com",
        Cosabcli = "C001",
        Tipo = "Compra",
        TipoOrden = "Mercado",
        Cantidad = 10,
        Instrumento = "ABC",
        Mercado = market,
        Moneda = "USD",
        Vigencia = "Día"
    };

    private sealed class FakeDocuSignService : IDocuSignPropuestas
    {
        private readonly Action? _beforeSend;
        private readonly bool _throwOnSend;
        public FakeDocuSignService(Action? beforeSend = null, bool throwOnSend = false)
        { _beforeSend = beforeSend; _throwOnSend = throwOnSend; }
        public FakeDocuSignService(bool throwOnSend) : this(null, throwOnSend) { }
        public int SendCalls { get; private set; }
        public int PrepareCalls { get; private set; }
        public string? Body { get; private set; }
        public string? FormalResponsible {get;private set;}
        public Task<DocuSignPreparacion> PrepareAsync(string code, CancellationToken ct)
        {
            PrepareCalls++;
            return Task.FromResult(new DocuSignPreparacion(Guid.NewGuid(), [new("Cliente", "Cliente", "+51999999999")]));
        }
        public Task<DocuSignEnvio> SendAsync(Propuesta p, PropuestaClienteCreateRequest request, DocuSignPreparacion plan, CancellationToken ct)
        {
            _beforeSend?.Invoke(); SendCalls++;
            FormalResponsible=p.NombreOperador;
            Body = $"{p.Mercado} {p.Tipo} {p.Instrumento} {p.Vigencia}";
            return Task.FromResult(new DocuSignEnvio(Guid.NewGuid(), !_throwOnSend, _throwOnSend ? "Pendiente" : null));
        }
    }

    private sealed class FakePropuestaRepository : IPropuestaRepository, IPropuestaSolicitudRepository
    {
        public bool EnvioConfirmado { get; set; }
        public bool SkipNextLookup { get; set; }
        public Task<PropuestaSolicitud?> FindAsync(int actorId, Guid solicitudId, CancellationToken ct)
        {
            if (SkipNextLookup) {SkipNextLookup = false; return Task.FromResult<PropuestaSolicitud?>(null);}
            return Task.FromResult(SavedProposal?.CreadoPorRepresentanteId == actorId && SavedProposal.SolicitudId == solicitudId
                ? new PropuestaSolicitud(SavedProposal.PropuestaId, SavedProposal.SolicitudHuella!, null, EnvioConfirmado) : null);
        }
        public int AddCalls { get; private set; }
        public Propuesta? SavedProposal { get; private set; }

        public Task AddAsync(Propuesta propuesta, CancellationToken cancellationToken = default)
        {
            if (propuesta.SolicitudId.HasValue && SavedProposal?.SolicitudId == propuesta.SolicitudId
                && SavedProposal.CreadoPorRepresentanteId == propuesta.CreadoPorRepresentanteId)
                throw new PropuestaSolicitudDuplicadaException(new Exception("Colision simulada de indice unico."));
            AddCalls++;
            propuesta.PropuestaId = 123;
            SavedProposal = propuesta;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IEnumerable<Propuesta>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IEnumerable<Propuesta>>([]);

        public Task<Propuesta?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(SavedProposal?.PropuestaId == id ? SavedProposal : null);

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
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> UpdatePassword(
            string correoCorporativo,
            string password,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task UpdateAsync(Representante representante, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

}
