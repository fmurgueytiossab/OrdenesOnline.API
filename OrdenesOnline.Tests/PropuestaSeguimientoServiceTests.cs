using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Tests.TestDoubles;

namespace OrdenesOnline.Tests;

public sealed class PropuestaSeguimientoServiceTests
{
    [Fact]
    public async Task ShowsBudgetAndReadsCurrencyFromTheTickerCatalog()
    {
        var nueva = Proposal(1, "BVL");
        nueva.Cantidad = 0;
        nueva.Monto = 4000.25m;
        var historica = Proposal(2, "BVL");
        historica.Cantidad = 0;
        historica.Monto = 2000;
        historica.Instrumento = "FUERA-DE-CATALOGO";
        var porCantidad = Proposal(3, "BVL");
        porCantidad.Monto = 600;

        var service = new PropuestaSeguimientoService(new FakeRepository(new(true, [nueva, historica, porCantidad])),
            new ValorService(new FakeValorRepository("02")));
        var items = (await service.Get(7, 1, 20)).Page!.Items
            .ToDictionary(item => item.CodigoOrden);

        Assert.Equal(0, items[1].CantidadPropuesta);
        Assert.Equal(4000.25m, items[1].Monto);
        Assert.Equal("USD", items[1].Moneda);
        Assert.Equal(2000m, items[2].Monto);
        Assert.Null(items[2].Moneda);
        Assert.Null(items[3].Monto);
    }

    [Fact] public async Task CreatorAndExecutorSeeTheWholeLifecycleAndOnlyTheExecutorCanMarkEntry()
    {
        var proposals=Enumerable.Range(1,5).Select(id=>Proposal(id,"BVL")).ToArray();
        foreach(var p in proposals){p.CreadoPorRepresentanteId=1;p.ResponsableOperacionRepresentanteId=7;}
        proposals[2].Estado=PropuestaEstados.Aceptado;proposals[3].Estado=PropuestaEstados.Ingresado;
        proposals[3].IngresadoPorRepresentanteId=7;proposals[3].FechaIngresoUtc=DateTime.UtcNow;
        proposals[4].Estado=PropuestaEstados.Cancelado;
        var signatures=new Dictionary<int,PropuestaFirmaSeguimiento>{
            [2]=new(){PropuestaId=2,EstadoSobre="sent"},
            [3]=new(){PropuestaId=3,EstadoSobre="completed",FirmasRequeridas=2,FirmasCompletadas=2,TotalFirmantes=2}
        };
        var names=new Dictionary<int,string>{{7,"Miguel"}};
        var service=new PropuestaSeguimientoService(new FakeRepository(new(true,proposals,signatures,NombresRepresentantes:names)));
        var first=(await service.Get(7,1,1)).Page!;Assert.Equal(5,first.TotalCount);
        var sent = Assert.Single(first.Items);
        Assert.Equal(2, sent.CodigoOrden);
        Assert.True(sent.PuedeCancelar);
        Assert.False(sent.PuedeMarcarIngresado);
        Assert.True(Assert.Single((await service.Get(7,2,1)).Page!.Items).PuedeMarcarIngresado);
        var entered=Assert.Single((await service.Get(7,5,1)).Page!.Items);Assert.Equal(4,entered.CodigoOrden);
        Assert.Equal("Miguel",entered.NombreIngresadoPor);Assert.Equal(DateTimeKind.Utc,entered.FechaIngresoUtc!.Value.Kind);
        var creator=(await service.Get(1,1,20)).Page!;Assert.Equal(5,creator.TotalCount);
        Assert.False(creator.Items.Single(p=>p.CodigoOrden==3).PuedeMarcarIngresado);
    }

    [Fact] public async Task LegacyProposalWithoutExecutorCannotBeMarkedEvenWhenThePortfolioAllowsIt()
    {
        var p=Proposal(1,"BVL");p.ResponsableOperacionRepresentanteId=null;p.Estado=PropuestaEstados.Aceptado;
        var signatures=new Dictionary<int,PropuestaFirmaSeguimiento>{{1,new(){PropuestaId=1,EstadoSobre="completed",FirmasRequeridas=1,FirmasCompletadas=1,TotalFirmantes=1}}};
        var service=new PropuestaSeguimientoService(new FakeRepository(new(true,[p],signatures,["C001"])));
        Assert.False(Assert.Single((await service.Get(7,1,20)).Page!.Items).PuedeMarcarIngresado);
    }
    [Theory]
    [InlineData("BVL", "BVL")]
    [InlineData("Local", "BVL")]
    [InlineData("01", "BVL")]
    [InlineData("98", "CANACCORD")]
    [InlineData("Canaccord Renta4", "CANACCORD")]
    [InlineData("Canaccord", "CANACCORD")]
    [InlineData("16", "EUROCLEAR")]
    [InlineData("Euroclear", "EUROCLEAR")]
    [InlineData("Extranjero", "EXTRANJERO")]
    public async Task ShowsDatawebProposalWithoutExternalOperation(string market, string channel)
    {
        var proposal = Proposal(1, market);
        proposal.Estado = PropuestaEstados.Aceptado;
        var result = await Service(proposal).Get(7, 1, 20);
        var item = Assert.Single(result.Page!.Items);
        Assert.Equal(channel, item.Mercado);
        Assert.Equal("PENDIENTE", item.Estado);
        Assert.False(item.PuedeMarcarIngresado);
        Assert.Equal(0m, item.CantidadEjecutada);
        Assert.Equal(0m, item.CantidadAnulada);
        Assert.Equal(proposal.Cantidad, item.CantidadPendiente);
        Assert.Equal(string.Empty, item.NumeroOperacion);
        Assert.Equal(proposal.PropuestaId, item.CodigoOrden);
    }

    [Fact]
    public async Task OnlyIncludesTodayInPeruWithStablePagination()
    {
        var (start, end) = PropuestaTrackingDay.GetUtcRange(DateTimeOffset.UtcNow);
        var first = Proposal(1, "BVL"); first.FechaRegistro = start;
        var second = Proposal(2, "Euroclear"); second.FechaRegistro = start;
        var yesterday = Proposal(3, "BVL"); yesterday.FechaRegistro = start.AddTicks(-1);
        var tomorrow = Proposal(4, "BVL"); tomorrow.FechaRegistro = end;
        var service = Service(first, second, yesterday, tomorrow);
        var result = await service.Get(7, 1, 1);
        Assert.Equal(2, result.Page!.TotalCount);
        Assert.Equal(2, Assert.Single(result.Page.Items).CodigoOrden);
        Assert.Equal(1, Assert.Single((await service.Get(7, 2, 1)).Page!.Items).CodigoOrden);
        Assert.Empty((await service.Get(7, int.MaxValue, 100)).Page!.Items);
    }

    [Fact]
    public async Task SupportsOneDateAndAnInclusiveRangeInPeru()
    {
        var desde = new DateOnly(2026, 10, 8);
        var hasta = new DateOnly(2026, 10, 9);
        var (start, end) = PropuestaTrackingDay.GetUtcRange(desde, hasta);
        var antes = Proposal(1, "BVL"); antes.FechaRegistro = start.AddSeconds(-1);
        var primero = Proposal(2, "BVL"); primero.FechaRegistro = start;
        var ultimo = Proposal(3, "BVL"); ultimo.FechaRegistro = end.AddSeconds(-1);
        var despues = Proposal(4, "BVL"); despues.FechaRegistro = end;
        var service = Service(antes, primero, ultimo, despues);

        Assert.Equal(new DateTime(2026, 10, 8, 5, 0, 0, DateTimeKind.Utc), start);
        Assert.Equal(new DateTime(2026, 10, 10, 5, 0, 0, DateTimeKind.Utc), end);
        var primeraPagina = (await service.Get(7, 1, 1, desde: desde, hasta: hasta)).Page!;
        Assert.Equal(2, primeraPagina.TotalCount);
        Assert.Equal(hasta, Assert.Single(primeraPagina.Items).FechaPropuesta);
        Assert.Equal(desde, Assert.Single((await service.Get(7, 2, 1, desde: desde, hasta: hasta)).Page!.Items).FechaPropuesta);
        Assert.Equal(2, Assert.Single((await service.Get(7, 1, 20, desde: desde)).Page!.Items).CodigoOrden);
        Assert.Equal(3, Assert.Single((await service.Get(7, 1, 20, hasta: hasta)).Page!.Items).CodigoOrden);
        Assert.Equal(PropuestaSeguimientoStatus.InvalidDates, (await service.Get(7, 1, 20, desde: hasta, hasta: desde)).Status);
    }

    [Fact]
    public async Task PrioritizesStatesBeforePaginationThenUsesNewestDateAndId()
    {
        var (start, _) = PropuestaTrackingDay.GetUtcRange(DateTimeOffset.UtcNow);
        var proposals = Enumerable.Range(1, 7).Select(id => Proposal(id, "BVL")).ToArray();
        foreach (var proposal in proposals) proposal.FechaRegistro = start.AddHours(1).AddMinutes(proposal.PropuestaId);
        proposals[0].Estado = PropuestaEstados.Ingresado;
        proposals[1].Estado = PropuestaEstados.Cancelado;
        proposals[2].Estado = PropuestaEstados.Aceptado;
        proposals[6].FechaRegistro = proposals[4].FechaRegistro;
        var signatures = new Dictionary<int, PropuestaFirmaSeguimiento>
        {
            [3] = new() { PropuestaId = 3, EstadoSobre = "completed", FirmasRequeridas = 1, FirmasCompletadas = 1, TotalFirmantes = 1 },
            [4] = new() { PropuestaId = 4, EstadoSobre = "sent" },
            [5] = new() { PropuestaId = 5, EstadoSobre = "sent" },
            [7] = new() { PropuestaId = 7, EstadoSobre = "sent" }
        };
        var service = new PropuestaSeguimientoService(new FakeRepository(new(true, proposals, signatures)));
        var first = (await service.Get(7, 1, 2)).Page!;
        Assert.Equal(7, first.TotalCount);
        Assert.Equal(new[] { 7, 5 }, first.Items.Select(p => p.CodigoOrden));
        Assert.Equal(new[] { 4, 3 }, (await service.Get(7, 2, 2)).Page!.Items.Select(p => p.CodigoOrden));
        Assert.Equal(new[] { 2, 6 }, (await service.Get(7, 3, 2)).Page!.Items.Select(p => p.CodigoOrden));
        Assert.Equal(1, Assert.Single((await service.Get(7, 4, 2)).Page!.Items).CodigoOrden);
    }

    [Fact]
    public void PeruDayDoesNotChangeAtUtcMidnight()
    {
        var range = PropuestaTrackingDay.GetUtcRange(DateTimeOffset.Parse("2026-09-08T04:59:59Z"));
        Assert.Equal(DateTime.Parse("2026-09-07T05:00:00Z").ToUniversalTime(), range.StartUtc);
        Assert.Equal(range.StartUtc.AddDays(1), range.EndUtc);
        var next = PropuestaTrackingDay.GetUtcRange(DateTimeOffset.Parse("2026-09-08T05:00:00Z"));
        Assert.Equal(range.EndUtc, next.StartUtc);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task RejectsInvalidPagination(int page, int size) =>
        Assert.Equal(PropuestaSeguimientoStatus.InvalidPagination, (await Service().Get(7, page, size)).Status);

    [Fact]
    public async Task RejectsMissingRepresentative()
    {
        var service = new PropuestaSeguimientoService(new FakeRepository(new(false, [])));
        Assert.Equal(PropuestaSeguimientoStatus.RepresentanteNotFound, (await service.Get(7, 1, 20)).Status);
    }

    [Theory]
    [InlineData("Pendiente", null, 0, "PENDIENTE", false)]
    [InlineData("Pendiente", "created", 0, "PENDIENTE", false)]
    [InlineData("Pendiente", "sent", 0, "ENVIADO", false)]
    [InlineData("Pendiente", "delivered", 1, "ENVIADO", false)]
    [InlineData("Aceptado", "completed", 1, "PENDIENTE", false)]
    [InlineData("Aceptado", "completed", 2, "FIRMADO", true)]
    [InlineData("Aceptado", null, 0, "PENDIENTE", false)]
    [InlineData("Cancelado", "declined", 1, "CANCELADO", false)]
    [InlineData("Pendiente", "voided", 0, "CANCELADO", false)]
    [InlineData("Ingresado", "completed", 2, "INGRESADO", false)]
    public async Task ShowsSignatureLifecycleAndOnlyAllowsEntryWithAllSignatures(
        string stored, string? envelope, int completed, string expected, bool canEnter)
    {
        var proposal = Proposal(1, "BVL"); proposal.Estado = stored;
        var signatures = new Dictionary<int, PropuestaFirmaSeguimiento>();
        if (envelope is not null) signatures[1] = new()
        {
            PropuestaId = 1, EstadoSobre = envelope, FirmasRequeridas = 2,
            FirmasCompletadas = completed, TotalFirmantes = 2
        };
        var service = new PropuestaSeguimientoService(new FakeRepository(new(true, [proposal], signatures)));
        var item = Assert.Single((await service.Get(7, 1, 20)).Page!.Items);
        Assert.Equal(expected, item.Estado);
        Assert.Equal(canEnter, item.PuedeMarcarIngresado);
    }

    private static Propuesta Proposal(int id, string market) => new()
    {
        PropuestaId = id, Mercado = market, Cosabcli = "C001", Tipo = "Compra",CreadoPorRepresentanteId=7,ResponsableOperacionRepresentanteId=7,
        Instrumento = "ABC", Cantidad = 100, Precio = 12.5m, FechaRegistro = DateTime.UtcNow
    };
    private static PropuestaSeguimientoService Service(params Propuesta[] proposals) =>
        new(new FakeRepository(new(true, proposals)));
    private sealed class FakeRepository(PropuestaSeguimientoSnapshot snapshot) : IPropuestaSeguimientoRepository
    {
        public Task<CancelarPropuestaStatus> CancelarAsync(int representanteId, int propuestaId,
            Func<SobreParaCancelar, CancellationToken, Task> cancelarSobre, CancellationToken ct) => throw new NotSupportedException();
        public Task<MarcarPropuestaIngresadaStatus> MarkEnteredAsync(int id, int proposal, CancellationToken token = default) =>
            Task.FromResult(MarcarPropuestaIngresadaStatus.NotSigned);
        public Task<PropuestaSeguimientoSnapshot> GetAsync(int id, DateTime startUtc, DateTime endUtc, CancellationToken token = default) =>
            Task.FromResult(snapshot);
    }
}
