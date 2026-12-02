using Microsoft.Data.SqlClient;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;
using OrdenesOnline.Infrastructure.Repositories;
using OrdenesOnline.Tests.TestDoubles;

namespace OrdenesOnline.Tests;

public sealed class ContactosClientesTests
{
    [Theory]
    [InlineData("PE", "987 654 321", "+51987654321")]
    [InlineData("PE", "051987654321", "+51987654321")]
    [InlineData("PE", "511987654321", "+51987654321")]
    [InlineData("PL", "512 345 678", "+48512345678")]
    [InlineData("US", "001 415 555 2671", "+14155552671")]
    [InlineData("US", "+001 (415) 555-2671", "+14155552671")]
    public async Task GuardaUnSoloCelularConElPrefijoInternacional(string pais, string numero, string esperado)
    {
        var repository = new RepositorySpy();
        var service = CreateService(repository);
        var result = await service.ActualizarAsync(1, "000001", new()
        {
            Revision = "r1", Celular = new() { Pais = pais, Numero = numero }
        }, default);

        Assert.Equal(esperado, result.Celular);
        Assert.Equal(pais, result.PaisCelular);
        Assert.Null(repository.Emailcli);
        Assert.Contains(service.PaisesTelefono, p => p.Pais == pais && esperado.StartsWith(p.Prefijo, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("PE", "+48512345678")]
    [InlineData("PE", "987654321;987654321")]
    [InlineData("PE", "987654321 ext. 10")]
    [InlineData(null, "987654321")]
    public async Task RechazaElCelularAmbiguoOIncompatible(string? pais, string numero)
    {
        var repository = new RepositorySpy();
        var service = CreateService(repository);
        var error = await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(1, "000001", new()
        {
            Revision = "r1", Celular = new() { Pais = pais, Numero = numero }
        }, default));

        Assert.Equal(400, error.StatusCode);
        Assert.Equal(0, repository.Saves);
    }

    [Fact]
    public async Task SerializaLosCorreosConPuntoYComaYCompruebaLaCapacidadDeLaColumna()
    {
        var repository = new RepositorySpy();
        var service = CreateService(repository);
        var result = await service.ActualizarAsync(1, "000001", new()
        {
            Revision = "r1", Correos = [" ana@example.test ", "ANA@example.test", "copia@example.test"]
        }, default);

        Assert.Equal("ana@example.test;copia@example.test", repository.Emailcli);
        Assert.Equal(["ana@example.test", "copia@example.test"], result.Correos);
        Assert.Null(repository.Nucel);
        var longAddress = new string('a', 60) + "@" + string.Join('.', Enumerable.Repeat(new string('b', 45), 3)) + ".test";
        var error = await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(1, "000001", new()
        {
            Revision = "r1", Correos = [longAddress, "z" + longAddress]
        }, default));
        Assert.Equal(400, error.StatusCode);
        Assert.Contains("400", error.Message);
        Assert.Equal(1, repository.Saves);
    }

    [LocalDbFact]
    public Task ListaYEditaContactosEnOpersabRevalidandoLaCarteraYLaRevision() =>
        RepresentantesPersistenceTests.WithDatabase(async dataweb =>
        {
            await Execute(dataweb, await DatabaseTestScripts.ReadCreate());
            await Execute(dataweb, """
                INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,Activo) VALUES
                    ('Representante','10000001','r1@example.test',0x01,1),
                    ('Otro representante','10000002','r2@example.test',0x02,1),
                    ('Baja','10000003','r3@example.test',0x03,0),
                    ('Sin gestor','10000004','r4@example.test',0x04,1);
                INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId,Activo)
                    VALUES (1,'G00001',1,1),(1,'G00003',1,1),(1,'G00004',1,0),(2,'G00002',1,1),(3,'G00001',1,1);
                INSERT dbo.GrupoRepresentante(Nombre,PuedeConsultarTodosClientes,ModificadoPorId) VALUES('Master',1,1);
                INSERT dbo.GrupoRepresentanteMiembro(GrupoId,RepresentanteId,ModificadoPorId) VALUES(1,1,1);
                INSERT dbo.CodeRepresentante(RepresentanteId,Cosabcli) VALUES(1,'000003'),(4,'000003');
                """);
            await RepresentantesPersistenceTests.WithDatabase(async opersab =>
            {
                await Execute(opersab, """
                    CREATE TABLE dbo.clientes(cosabcli varchar(6) NOT NULL PRIMARY KEY, nombres varchar(60) NOT NULL,
                        apepat varchar(30) NOT NULL, apemat varchar(30) NOT NULL, descli varchar(60) NOT NULL,
                        tipercli char(1) NOT NULL, fg_mancomunado char(1) NOT NULL, estado char(1) NOT NULL,
                        gestor varchar(6) NOT NULL, emailcli varchar(400) NOT NULL, nucel varchar(15) NOT NULL);
                    CREATE TABLE dbo.clientes_apoderados(cosabcli varchar(6) NOT NULL, item numeric(2,0) NOT NULL,
                        tipo_apo char(2) NOT NULL, nombres varchar(60) NOT NULL, apepat varchar(30) NOT NULL,
                        apemat varchar(30) NOT NULL, nucel varchar(15) NOT NULL, PRIMARY KEY(cosabcli,item,tipo_apo));
                    CREATE TABLE dbo.clientes_bloqueos(cosabcli varchar(6) NOT NULL, glosa varchar(100) NULL);
                    INSERT dbo.clientes VALUES
                        ('000001','Ana','Garcia','Ruiz','Nombre historico','1','N','0','G00001','correo-legado','987654321'),
                        ('000002','','','','Cuenta conjunta','1','S','0','G00001','uno@example.test; dos@example.test','0014155552671'),
                        ('000003','Otros','Perez','','Otra persona','1','N','0','G00002','privado@example.test',''),
                        ('000004','Sin asignar','Vega','','Sin asignar','1','N','0','','',''),
                        ('000005','','','','Persona juridica','2','N','0','G00001','',''),
                        ('000006','Inactivo','Fernandez','','Persona inactiva','1','N','9','G00001','',''),
                        ('000007','','','','Cuenta con marca M','1','M','0','G00003','',''),
                        ('000008','Otro','','','Gestor retirado','1','N','0','G00004','','');
                    INSERT dbo.clientes_apoderados VALUES
                        ('000002',1,'01',' Ana ','Garcia','Ruiz',''),
                        ('000002',2,'01','Juan','Vega','',''),
                        ('000007',1,'01','Eva','Rojas','Soto',''),
                        ('000007',1,'02','Luis','Duran','','+51987654322'),
                        ('000007',3,'01','Raul','Perez','Diaz',''),
                        ('000003',1,'01','Otro','Perez','','');
                    """);

                await using var app = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(dataweb.ConnectionString).Options);
                await using var clientDb = new OpersabContactosDbContext(new DbContextOptionsBuilder<OpersabContactosDbContext>().UseSqlServer(opersab.ConnectionString).Options);
                var clock = new FixedTimeProvider("2026-12-02T15:30:00Z");
                var config = new RepresentantesConfiguracionRepository(app, clock);
                var service = new ContactosClientesService(new ContactosClientesRepository(clientDb, app, config, clock),
                    NullLogger<ContactosClientesService>.Instance, new Dominios());
                var page = await service.ListarAsync(1, null, 2, 2, default);
                Assert.Equal(3, page.Total);
                Assert.Equal(2, page.Pagina);
                Assert.Single(page.Clientes);
                var all = await service.ListarAsync(1, null, 1, 10, default);
                Assert.Equal(["000001", "000002", "000007"], all.Clientes.Select(x => x.Cosabcli).Order().ToArray());
                Assert.All(all.Clientes, x => Assert.True(x.PuedeEditar));
                Assert.All(all.Clientes.Where(x => x.Cosabcli is "000002" or "000007"), x => Assert.True(x.EsMancomunado));
                Assert.Empty((await service.ListarAsync(4, null, 1, 10, default)).Clientes);
                Assert.Equal(401, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ListarAsync(3, null, 1, 5, default))).StatusCode);
                Assert.Equal("000003", Assert.Single((await service.ListarAsync(2, null, 1, 10, default)).Clientes).Cosabcli);

                var natural = Assert.Single((await service.ListarAsync(1, "Ana Ruiz", 1, 5, default)).Clientes);
                Assert.Equal("Garcia", natural.ApellidoPaterno);
                Assert.Equal("Ruiz", natural.ApellidoMaterno);
                Assert.Equal(404, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(1, "000003",
                    new() { Revision = "ajena", Correos = [] }, default))).StatusCode);
                Assert.Equal(404, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(2, natural.Cosabcli,
                    new() { Revision = natural.Revision, Correos = [] }, default))).StatusCode);

                var saved = await service.ActualizarAsync(1, natural.Cosabcli, new()
                {
                    Revision = natural.Revision, Celular = new() { Pais = "PE", Numero = "987654321" }
                }, default);
                Assert.Equal("+51987654321", saved.Celular);
                Assert.Equal(["correo-legado"], saved.Correos);
                Assert.Equal(409, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(1, natural.Cosabcli,
                    new() { Revision = natural.Revision, Correos = [] }, default))).StatusCode);

                var joint = all.Clientes.Single(x => x.Cosabcli == "000002");
                Assert.Equal("Cuenta conjunta", joint.Descripcion);
                Assert.Equal("US", joint.PaisCelular);
                Assert.Equal(["Ana Garcia Ruiz", "Juan Vega"], joint.Firmantes.Select(x => x.NombreCompleto));
                Assert.All(joint.Firmantes, x => Assert.Empty(x.Celular));
                var updated = await service.ActualizarAsync(1, joint.Cosabcli, new()
                {
                    Revision = joint.Revision, Correos = ["nuevo@example.test", "otro@example.test"],
                    Celular = new() { Pais = "PL", Numero = "512345678" },
                    CelularesFirmantes = [CelularFirmante(1, "01", "987654321"), CelularFirmante(2, "01", "987654320")]
                }, default);
                Assert.Equal(["nuevo@example.test", "otro@example.test"], updated.Correos);
                Assert.Equal("+48512345678", updated.Celular);
                Assert.Equal(["+51987654321", "+51987654320"], updated.Firmantes.Select(x => x.Celular));
                Assert.Equal("Cuenta conjunta|G00001|nuevo@example.test;otro@example.test|+48512345678",
                    await Scalar(opersab, "SELECT CONCAT(descli,'|',gestor,'|',emailcli,'|',nucel) FROM dbo.clientes WHERE cosabcli='000002';"));

                var tres = all.Clientes.Single(x => x.Cosabcli == "000007");
                Assert.Equal(["Eva Rojas Soto", "Luis Duran", "Raul Perez Diaz"], tres.Firmantes.Select(x => x.NombreCompleto));
                var duplicado = await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(1, tres.Cosabcli,
                    new() { Revision = tres.Revision, CelularesFirmantes = [CelularFirmante(1, "01", "987654322")] }, default));
                Assert.Equal(400, duplicado.StatusCode);
                var ajeno = await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(1, tres.Cosabcli,
                    new() { Revision = tres.Revision, CelularesFirmantes = [CelularFirmante(2, "01", "987654323")] }, default));
                Assert.Equal(400, ajeno.StatusCode);
                var guardado = await service.ActualizarAsync(1, tres.Cosabcli, new()
                {
                    Revision = tres.Revision, CelularesFirmantes = [CelularFirmante(1, "02", "987654324")]
                }, default);
                Assert.Equal(["", "+51987654324", ""], guardado.Firmantes.Select(x => x.Celular));
                Assert.Equal("+51987654324", await Scalar(opersab, "SELECT nucel FROM dbo.clientes_apoderados WHERE cosabcli='000007' AND item=1 AND tipo_apo='02';"));
                Assert.Equal("", await Scalar(opersab, "SELECT nucel FROM dbo.clientes_apoderados WHERE cosabcli='000007' AND item=1 AND tipo_apo='01';"));
                Assert.Equal(409, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(1, tres.Cosabcli,
                    new() { Revision = tres.Revision, CelularesFirmantes = [CelularFirmante(3, "01", "987654323")] }, default))).StatusCode);
                Assert.Equal(404, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(2, tres.Cosabcli,
                    new() { Revision = guardado.Revision, CelularesFirmantes = [CelularFirmante(3, "01", "987654323")] }, default))).StatusCode);

                var repetido = await service.ActualizarAsync(1, tres.Cosabcli, new()
                {
                    Revision = guardado.Revision, CelularesFirmantes = [CelularFirmante(1, "02", "987654324")]
                }, default);
                Assert.Equal(guardado.Revision, repetido.Revision);

                var auditoria = await config.AuditAsync(default);
                Assert.Equal(3, auditoria.Count);
                Assert.All(auditoria, fila =>
                {
                    Assert.Equal(1, fila.ActorRepresentanteId);
                    Assert.Equal("contacto-cliente", fila.Entidad);
                    Assert.Equal(clock.GetUtcNow().UtcDateTime, fila.FechaUtc);
                    Assert.Null(fila.AntesJson);
                });
                Assert.Equal("""
                    {"Campos":["clientes.nucel"],"Firmantes":[]}
                    """, auditoria.Single(x => x.Clave == "000001").DespuesJson);
                using var detalleConjunta = JsonDocument.Parse(auditoria.Single(x => x.Clave == "000002").DespuesJson);
                Assert.Equal(["clientes.emailcli", "clientes.nucel", "clientes_apoderados.nucel"],
                    detalleConjunta.RootElement.GetProperty("Campos").EnumerateArray().Select(x => x.GetString()));
                Assert.Equal("""
                    [{"Item":1,"TipoApo":"01"},{"Item":2,"TipoApo":"01"}]
                    """, detalleConjunta.RootElement.GetProperty("Firmantes").GetRawText());
                Assert.Equal("""
                    {"Campos":["clientes_apoderados.nucel"],"Firmantes":[{"Item":1,"TipoApo":"02"}]}
                    """, auditoria.Single(x => x.Clave == "000007").DespuesJson);

                await using var replica = new OpersabDbContext(new DbContextOptionsBuilder<OpersabDbContext>().UseSqlServer(opersab.ConnectionString).Options);
                var buscados = Assert.Single(await new ClienteRepository(replica).SearchAsync("Cuenta conjunta", 10, ["G00001"]));
                Assert.Equal(updated.Firmantes.Select(x => (x.NombreCompleto, x.Celular)),
                    buscados.Firmantes.Select(x => (x.NombreCompleto, x.Celular)));

                clientDb.ChangeTracker.Clear();
                await Execute(opersab, "UPDATE dbo.clientes SET gestor='G00002' WHERE cosabcli='000001';");
                Assert.Equal(404, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(1, natural.Cosabcli,
                    new() { Revision = saved.Revision, Correos = [] }, default))).StatusCode);
                await Execute(dataweb, "UPDATE dbo.RepresentanteGestor SET Activo=0 WHERE RepresentanteId=1 AND CodigoGestor='G00001';");
                Assert.Equal("000007", Assert.Single((await service.ListarAsync(1, null, 1, 10, default)).Clientes).Cosabcli);
                Assert.Equal(404, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(1, joint.Cosabcli,
                    new() { Revision = updated.Revision, Celular = new() { Pais = "PE", Numero = "987654321" } }, default))).StatusCode);
                Assert.Equal("correo-legado", await Scalar(opersab, "SELECT emailcli FROM dbo.clientes WHERE cosabcli='000001';"));

                await Execute(dataweb, """
                    ALTER TABLE dbo.RepresentanteConfiguracionAuditoria WITH NOCHECK
                    ADD CONSTRAINT CK_PruebaRechazoContacto CHECK (Entidad <> 'contacto-cliente');
                    """);
                await Assert.ThrowsAsync<DbUpdateException>(() => service.ActualizarAsync(1, tres.Cosabcli, new()
                {
                    Revision = guardado.Revision, CelularesFirmantes = [CelularFirmante(1, "02", "987654325")]
                }, default));
                Assert.Equal("+51987654324", await Scalar(opersab, "SELECT nucel FROM dbo.clientes_apoderados WHERE cosabcli='000007' AND item=1 AND tipo_apo='02';"));
                Assert.Equal(3, (await config.AuditAsync(default)).Count);
            });
        });

    private static async Task Execute(SqlConnection db, string sql)
    {
        await using var command = new SqlCommand(sql, db);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string?> Scalar(SqlConnection db, string sql)
    {
        await using var command = new SqlCommand(sql, db);
        return (string?)await command.ExecuteScalarAsync();
    }

    [Theory]
    [InlineData("051987654321", "PE", "987654321", "+51987654321", false)]
    [InlineData("51987654321", "PE", "987654321", "+51987654321", false)]
    [InlineData("511987654321", "PE", "987654321", "+51987654321", false)]
    [InlineData("0051 (1) 987 654 321", "PE", "987654321", "+51987654321", false)]
    [InlineData("51198765432", "PE", "998765432", "+51998765432", true)]
    [InlineData("+51 1 98765432", "PE", "998765432", "+51998765432", true)]
    [InlineData("48512345678", "PL", "512345678", "+48512345678", false)]
    [InlineData("+0014155552671", "US", "4155552671", "+14155552671", false)]
    [InlineData("+68271234", "CK", "71234", "+68271234", false)]
    [InlineData("987654321", null, "987654321", null, false)]
    [InlineData("5112345678", null, "5112345678", null, false)]
    public async Task PrecargaElPaisCuandoElNumeroTieneUnPrefijoReconocible(string valor, string? pais, string numero,
        string? sugerido, bool historico)
    {
        var repository = new RepositorySpy { CelularVigente = valor };
        var service = CreateService(repository);
        var row = Assert.Single((await service.ListarAsync(1, null, 1, 5, default)).Clientes);
        Assert.Equal(valor, row.Celular);
        Assert.Equal(pais, row.PaisCelular);
        Assert.Equal(numero, row.NumeroNacional);
        Assert.Equal(sugerido, row.CelularSugerido);
        Assert.Equal(historico, row.CelularHistorico);
        Assert.Equal(0, repository.Saves);
    }

    [Fact]
    public async Task VerificaSoloCorreosNuevosYConservaLosExistentes()
    {
        var repository = new RepositorySpy { CorreoVigente = "legado;vigente@example.test" };
        var dominios = new Dominios();
        var service = CreateService(repository, dominios);
        var request = new ActualizarContactoRequest { Revision = "r1", Correos = ["legado", "nuevo@sin-correo.test"] };
        var error = await Assert.ThrowsAsync<RepresentantesBusinessException>(() => service.ActualizarAsync(1, "000001", request, default));
        Assert.Equal(400, error.StatusCode);
        Assert.Equal(0, repository.Saves);
        Assert.Equal(["sin-correo.test"], dominios.Consultados);

        var result = await service.ActualizarAsync(1, "000001", new()
        {
            Revision = "r1", Correos = ["legado", "vigente@example.test", "nuevo@example.test"]
        }, default);
        Assert.Equal(["legado", "vigente@example.test", "nuevo@example.test"], result.Correos);
        Assert.Equal(["sin-correo.test", "example.test"], dominios.Consultados);
    }

    private static ContactosClientesService CreateService(RepositorySpy repository, Dominios? dominios = null) =>
        new(repository, NullLogger<ContactosClientesService>.Instance, dominios ?? new Dominios());

    private static EditarCelularFirmanteRequest CelularFirmante(decimal item, string tipo, string numero) =>
        new() { Item = item, TipoApo = tipo, Celular = new() { Pais = "PE", Numero = numero } };

    private sealed class Dominios : IVerificadorDominioCorreo
    {
        public List<string> Consultados { get; } = [];

        public Task<bool> TieneRutaDeCorreoAsync(string dominio, CancellationToken ct)
        {
            Consultados.Add(dominio);
            return Task.FromResult(dominio != "sin-correo.test");
        }
    }

    private sealed class RepositorySpy : IContactosClientesRepository
    {
        public string CorreoVigente { get; init; } = "";
        public string CelularVigente { get; init; } = "";
        public string? Emailcli { get; private set; }
        public string? Nucel { get; private set; }
        public int Saves { get; private set; }

        public Task<PaginaContactoClienteRegistro> ListarAsync(int representanteId, string busqueda, int pagina, int tamanoPagina,
            CancellationToken ct) => Task.FromResult(new PaginaContactoClienteRegistro(pagina, 1,
            [new("000001", "Ana", "Garcia", "Ruiz", false, "", CorreoVigente, CelularVigente, true, "r1")]));

        public Task<string> LeerCorreoParaEditarAsync(int representanteId, string cosabcli, string revision, CancellationToken ct) =>
            Task.FromResult(CorreoVigente);

        public Task<ContactoClienteRegistro> ActualizarAsync(int representanteId, string cosabcli, string revision,
            string? emailcli, string? nucel, IReadOnlyList<CambioCelularFirmante> celularesFirmantes, CancellationToken ct)
        {
            Emailcli = emailcli;
            Nucel = nucel;
            Saves++;
            return Task.FromResult(new ContactoClienteRegistro(cosabcli, "Ana", "Garcia", "Ruiz", false, "",
                emailcli ?? "", nucel ?? "", true, "r2"));
        }
    }
}
