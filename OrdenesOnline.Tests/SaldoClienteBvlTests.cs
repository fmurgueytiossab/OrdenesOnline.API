using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;
using OrdenesOnline.Infrastructure.Repositories;
using OrdenesOnline.Tests.TestDoubles;

namespace OrdenesOnline.Tests;

public sealed class SaldoClienteBvlTests
{
    [Theory]
    [InlineData("PEN", 150.2)]
    [InlineData("USD", -123.45)]
    public async Task ElEndpointAnteriorConservaLaMonedaYElDiaDeLima(string moneda, decimal importe)
    {
        var repo = new Saldos();
        var saldo = await Servicio(repo).ConsultarAsync(1, "028327", moneda, default);

        Assert.Equal(("028327", new DateOnly(2026, 12, 2)), repo.Consulta);
        Assert.Equal(new(moneda, importe, new DateOnly(2026, 12, 2)), saldo);
    }

    [Theory]
    [InlineData(1, "000002", "PEN", 404)]
    [InlineData(2, "028327", "USD", 401)]
    [InlineData(1, "028327", "EUR", 400)]
    public async Task RechazaUnaConsultaNoAutorizadaOInvalida(int actor, string codigo, string moneda, int estado)
    {
        var repo = new Saldos();
        var error = await Assert.ThrowsAsync<RepresentantesBusinessException>(() =>
            Servicio(repo).ConsultarAsync(actor, codigo, moneda, default));

        Assert.Equal(estado, error.StatusCode);
        Assert.Null(repo.Consulta);
    }

    [LocalDbFact]
    public Task ElRepositorioUsaLaEmpresaMonedaFechaYExclusionesDelReporte() =>
        RepresentantesPersistenceTests.WithDatabase(async connection =>
        {
            await using (var setup = new SqlCommand("""
                CREATE TABLE dbo.parini(cia char(3) PRIMARY KEY, codcp1 varchar(6), codcp2 varchar(6));
                CREATE TABLE dbo.clientes(cosabcli varchar(6) PRIMARY KEY, estado char(1));
                INSERT dbo.parini VALUES ('019','000002','000003'),('SYS',NULL,NULL);
                INSERT dbo.clientes VALUES ('028327','0'),('000002','0'),('S80061','0'),('000004','9');
                """, connection))
                await setup.ExecuteNonQueryAsync();
            await using (var function = new SqlCommand("""
                CREATE FUNCTION dbo.fn_getSaldoCta(@cia char(3), @fecha date, @cliente varchar(6), @moneda char(2))
                RETURNS decimal(18,2) AS
                BEGIN
                    RETURN CASE WHEN @cia = '019' AND @fecha = '20261202' AND @cliente = '028327'
                        THEN CASE @moneda WHEN '01' THEN 150.20 WHEN '02' THEN -30.40 END
                        ELSE 999.99 END;
                END;
                """, connection))
                await function.ExecuteNonQueryAsync();

            await using var context = new OpersabContactosDbContext(
                new DbContextOptionsBuilder<OpersabContactosDbContext>().UseSqlServer(connection).Options);
            var repository = new SaldoClienteBvlRepository(context);
            var fecha = new DateOnly(2026, 12, 2);

            Assert.Equal(new SaldosClienteBvlDTO(150.20m, -30.40m, fecha),
                await repository.ConsultarSaldosAsync("028327", fecha, default));
            Assert.Equal(new SaldosClienteBvlDTO(0m, 0m, fecha), await repository.ConsultarSaldosAsync("000002", fecha, default));
            Assert.Equal(new SaldosClienteBvlDTO(0m, 0m, fecha), await repository.ConsultarSaldosAsync("S80061", fecha, default));
            Assert.Null(await repository.ConsultarSaldosAsync("000004", fecha, default));
        });

    [Fact]
    public async Task AjustaLaBaseConComprasYVentasQueSiguenPendientesDeRegistro()
    {
        var repo = new Saldos();
        var servicio = Servicio(repo);
        var saldo = await servicio.ConsultarTenenciaAsync(1, "028327", " volcabc1 ", default);

        Assert.Equal(new TenenciaClienteBvlDTO("VOLCABC1", false, 103m, new DateOnly(2026, 12, 2)), saldo);
        var error = await Assert.ThrowsAsync<RepresentantesBusinessException>(() =>
            servicio.ConsultarTenenciaAsync(1, "000002", "VOLCABC1", default));
        Assert.Equal(404, error.StatusCode);
        Assert.Equal(1, repo.ConsultasTenencia);
    }

    [LocalDbFact]
    public Task TenenciaUsaCavaliYDescuentaLaParteYaContabilizadaEnMovval() =>
        RepresentantesPersistenceTests.WithDatabase(async connection =>
        {
            await using var setup = new SqlCommand("""
                CREATE TABLE dbo.clientes(cosabcli varchar(6) PRIMARY KEY, estado char(1));
                CREATE TABLE dbo.valores(cosabval varchar(6) PRIMARY KEY,mnemo varchar(15),comer char(2),tival char(1),estado char(1));
                CREATE TABLE dbo.trnval(trn varchar(4) PRIMARY KEY,titrn char(1));
                CREATE TABLE dbo.movval(cia char(3),fchope date,cosabcli varchar(6),cosabval varchar(6),comer char(2),
                    estado char(1),nupol varchar(10),trnval varchar(4),monto decimal(18,6));
                CREATE TABLE dbo.asignacion(cia char(3),fchope date,nuope int,itemord int,fg_cv char(1),cosabcli varchar(6),
                    cosabval varchar(6),comer char(2),estado char(1),nupol varchar(10),qtacc decimal(18,4));
                CREATE TABLE dbo.elex_rueda_2_tmp(cia char(3),fch_ejec date,nuope int,itemord int,fg_cv char(1),cosabcli varchar(6),
                    cosabval varchar(6),tipo_reg char(1),estado char(1),qt_ejec decimal(18,4),estado_elex varchar(10),fg_origen char(1));
                INSERT dbo.clientes VALUES ('028327','0'),('000002','0');
                INSERT dbo.valores VALUES ('Y0001','VOLCABC1','01','1','0'),('Y0002','BONO LOCAL','01','9','0'),
                    ('Y0003','EXTERNO','98','1','0'),('Y0004','SIN TENENCIA','01','2','0');
                INSERT dbo.trnval VALUES ('M','M'),('E','E'),('B','B'),('G','G'),('R','R');
                INSERT dbo.movval VALUES
                    ('019','20261201','028327','Y0001','01','0','','M',100),
                    ('019','20261202','028327','Y0001','01','0','P01','M',20),
                    ('019','20261202','028327','Y0001','01','0','','G',-10),
                    ('019','20261202','028327','Y0001','01','0','','R',-3),
                    ('019','20261202','028327','Y0001','01','0','','B',-2),
                    ('019','20261202','028327','Y0001','98','0','','M',400),
                    ('019','20261203','028327','Y0001','01','0','','M',300),
                    ('019','20261202','028327','Y0001','01','9','','M',200),
                    ('019','20261202','000002','Y0001','01','0','','M',10000),
                    ('019','20261201','028327','Y0002','01','0','','M',50000),
                    ('019','20261202','028327','Y0002','01','0','B01','E',1000);
                INSERT dbo.asignacion VALUES
                    ('019','20261202',101,1,'C','028327','Y0001','01','0','P01',20),
                    ('019','20261202',101,1,'C','028327','Y0001','01','0','P02',10),
                    ('019','20261202',201,1,'C','028327','Y0002','01','0','B01',1000);
                INSERT dbo.elex_rueda_2_tmp VALUES
                    ('019','20261202',101,1,'C','028327','Y0001','O','0',30,'','O'),
                    ('019','20261202',102,1,'V','028327','Y0001','O','0',7,'','O'),
                    ('019','20261202',102,1,'V','028327','Y0001','P','0',7,'','O'),
                    ('019','20261202',103,1,'C','028327','Y0001','O','0',20,'CC','O'),
                    ('019','20261202',104,1,'C','028327','Y0001','O','0',20,'','M'),
                    ('019','20261202',105,1,'C','028327','Y0001','O','9',20,'','O'),
                    ('019','20261201',106,1,'V','028327','Y0001','O','0',20,'','O'),
                    ('019','20261202',107,1,'V','000002','Y0001','O','0',20,'','O'),
                    ('019','20261202',201,1,'C','028327','Y0002','O','0',1000,'','O'),
                    ('019','20261202',202,1,'V','028327','Y0002','O','0',250.125,'','O'),
                    ('019','20261202',301,1,'C','028327','Y0004','O','0',9,'','O');
                """, connection);
            await setup.ExecuteNonQueryAsync();

            await using var context = new OpersabContactosDbContext(
                new DbContextOptionsBuilder<OpersabContactosDbContext>().UseSqlServer(connection).Options);
            var repository = new SaldoClienteBvlRepository(context);
            var fecha = new DateOnly(2026, 12, 2);

            Assert.Equal(new TenenciaClienteBvlRegistro(false, 105m, 10m, 7m),
                await repository.ConsultarTenenciaAsync("028327", "VOLCABC1", fecha, default));
            Assert.Equal(new TenenciaClienteBvlRegistro(true, 51000m, 0m, 250.125m),
                await repository.ConsultarTenenciaAsync("028327", "BONO LOCAL", fecha, default));
            Assert.Equal(new TenenciaClienteBvlRegistro(false, 0m, 9m, 0m),
                await repository.ConsultarTenenciaAsync("028327", "SIN TENENCIA", fecha, default));
            Assert.Null(await repository.ConsultarTenenciaAsync("028327", "EXTERNO", fecha, default));
        });

    private static SaldoClienteBvlService Servicio(Saldos saldos) =>
        new(new Cartera(), saldos, new FixedTimeProvider("2026-12-03T02:00:00Z"));

    private sealed class Cartera : IRepresentanteClientScopeRepository
    {
        public Task<RepresentanteClientScope> GetAsync(int representanteId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new RepresentanteClientScope(representanteId == 1, [], ["028327"]));
    }

    private sealed class Saldos : ISaldoClienteBvlRepository
    {
        public (string Codigo, DateOnly Fecha)? Consulta { get; private set; }
        public int ConsultasTenencia { get; private set; }

        public Task<SaldosClienteBvlDTO?> ConsultarSaldosAsync(string cosabcli, DateOnly fecha, CancellationToken ct)
        {
            Consulta = (cosabcli, fecha);
            return Task.FromResult<SaldosClienteBvlDTO?>(new(150.20m, -123.45m, fecha));
        }

        public Task<TenenciaClienteBvlRegistro?> ConsultarTenenciaAsync(string cosabcli, string instrumento, DateOnly fecha,
            CancellationToken ct)
        {
            ConsultasTenencia++;
            return Task.FromResult<TenenciaClienteBvlRegistro?>(new(false, 100m, 10m, 7m));
        }
    }
}
